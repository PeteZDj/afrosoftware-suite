package com.afrosoftware.suite;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.FutureTask;
import java.util.concurrent.TimeUnit;

public final class UpdateJob extends JobService {
    static final String OPEN_UPDATES = "com.afrosoftware.suite.OPEN_UPDATES";
    private static final int JOB_ID = 120;
    private static final int NOTIFICATION_ID = 121;
    private static final String CHANNEL = "app_updates";
    private JobParameters active;
    private FutureTask<Void> work;

    private static SharedPreferences preferences(Context context) {
        return context.getSharedPreferences("app_updates", Context.MODE_PRIVATE);
    }

    static boolean enabled(Context context) {
        return preferences(context).getBoolean("automatic", true);
    }

    static void setEnabled(Context context, boolean enabled) {
        preferences(context).edit().putBoolean("automatic", enabled).apply();
        schedule(context);
        if (!enabled) clearNotice(context);
    }

    static void schedule(Context context) {
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (!enabled(context)) {
            scheduler.cancel(JOB_ID);
        } else if (scheduler.getPendingJob(JOB_ID) == null) {
            scheduler.schedule(new JobInfo.Builder(JOB_ID, new ComponentName(context, UpdateJob.class))
                .setRequiredNetworkType(JobInfo.NETWORK_TYPE_UNMETERED)
                .setPeriodic(TimeUnit.HOURS.toMillis(6))
                .setPersisted(true)
                .build());
        }
    }

    static void clearNotice(Context context) {
        context.getSystemService(NotificationManager.class).cancel(NOTIFICATION_ID);
    }

    @Override public boolean onStartJob(JobParameters params) {
        if (!enabled(this)) return false;
        active = params;
        work = new FutureTask<>(() -> {
            boolean retry = stageUpdates();
            new Handler(Looper.getMainLooper()).post(() -> {
                if (active != params) return;
                active = null;
                work = null;
                jobFinished(params, retry);
            });
            return null;
        });
        new Thread(work, "AfroSoftware update check").start();
        return true;
    }

    @Override public boolean onStopJob(JobParameters params) {
        if (active != null && active.getJobId() == params.getJobId()) {
            active = null;
            work.cancel(true);
            work = null;
        }
        return enabled(this);
    }

    private boolean stageUpdates() {
        Catalog catalog = new Catalog(this);
        List<String> ready = new ArrayList<>();
        boolean retry = false;
        try {
            for (Catalog.App app : catalog.refresh()) {
                if (Thread.currentThread().isInterrupted() || !enabled(this)) return false;
                PackageInfo current = catalog.installed(app.id);
                if (current == null || current.getLongVersionCode() >= app.code || !app.supported()) continue;
                try {
                    if (!catalog.isDownloaded(app)) catalog.download(app, percent -> {});
                    ready.add(app.id + ":" + app.code + ":" + app.hash);
                } catch (InterruptedException canceled) {
                    Thread.currentThread().interrupt();
                    return false;
                } catch (Exception unavailable) {
                    Log.w("AfroSoftwareUpdates", "Could not stage " + app.id + " " + app.version, unavailable);
                    retry = true;
                }
            }
        } catch (Exception unavailable) {
            Log.w("AfroSoftwareUpdates", "Could not refresh the signed catalog", unavailable);
            return true;
        }
        if (!Thread.currentThread().isInterrupted() && enabled(this)) notifyReady(ready);
        return retry;
    }

    private void notifyReady(List<String> ready) {
        if (ready.isEmpty()) {
            clearNotice(this);
            preferences(this).edit().remove("notified_releases").apply();
            return;
        }
        String releases = String.join(",", ready);
        NotificationManager manager = getSystemService(NotificationManager.class);
        if (releases.equals(preferences(this).getString("notified_releases", "")) ||
            !manager.areNotificationsEnabled() ||
            (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)
                != PackageManager.PERMISSION_GRANTED)) return;
        manager.createNotificationChannel(new NotificationChannel(
            CHANNEL, "App updates", NotificationManager.IMPORTANCE_DEFAULT));
        Intent open = new Intent(this, MainActivity.class).setAction(OPEN_UPDATES);
        PendingIntent view = PendingIntent.getActivity(this, NOTIFICATION_ID, open,
            PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        int count = ready.size();
        manager.notify(NOTIFICATION_ID, new Notification.Builder(this, CHANNEL)
            .setSmallIcon(android.R.drawable.stat_sys_download_done)
            .setContentTitle(count == 1 ? "App update ready" : count + " app updates ready")
            .setContentText("Tap to review and install your verified updates.")
            .setContentIntent(view)
            .setAutoCancel(true)
            .build());
        preferences(this).edit().putString("notified_releases", releases).apply();
    }
}
