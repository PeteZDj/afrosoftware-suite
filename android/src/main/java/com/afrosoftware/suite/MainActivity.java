package com.afrosoftware.suite;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Build;
import android.provider.Settings;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import androidx.core.content.FileProvider;
import java.io.File;
import java.io.FileInputStream;
import java.io.OutputStream;
import java.util.*;
import java.util.concurrent.*;

public class MainActivity extends Screen {
    static final String SITE="https://afrosoftware.com/";
    static final int FILE=54, SOURCE=55, INSTALL=56, SAVE=57;
    static final String DESKSYNC="com.afrosoftware.desksync";
    final ExecutorService worker=Executors.newSingleThreadExecutor();
    final ExecutorService accountWorker=Executors.newSingleThreadExecutor();
    Catalog catalog;
    SuiteAccount account;
    Future<?> signIn;
    List<Catalog.App> apps=Collections.emptyList();
    WebView web;
    ScrollView store;
    LinearLayout shelf,bar;
    TextView status;
    Button siteTab,storeTab,reload;
    ProgressBar progress;
    ValueCallback<Uri[]> selection;
    String pending;
    boolean inStore,busy,loading;
    boolean updatesOnly, downloadedOnly, installedOnly;
    String searchText="";
    File export;
    @Override public void onCreate(Bundle state){
        super.onCreate(state);setup();catalog=new Catalog(this);account=new SuiteAccount(this);
        UpdateJob.schedule(this);
        bar=new LinearLayout(this);bar.setGravity(Gravity.CENTER_VERTICAL);bar.setBackgroundColor(Color.WHITE);
        bar.setPadding(dp(8),0,dp(6),0);root.addView(bar);
        ImageView mark=new ImageView(this);mark.setImageResource(R.drawable.app_icon);mark.setContentDescription("AfroSoftware");
        bar.addView(mark,new LinearLayout.LayoutParams(dp(38),dp(38)));
        storeTab=action(bar,"App store",()->showStore(true));siteTab=action(bar,"Website",()->showStore(false));
        bar.addView(new View(this),new LinearLayout.LayoutParams(0,1,1));
        Button menu=action(bar,"Account",this::accountMenu);menu.setMinWidth(0);menu.setMinimumWidth(0);
        web=new WebView(this);root.addView(web,new LinearLayout.LayoutParams(-1,0,1));
        configureWebsite();
        store=new ScrollView(this);root.addView(store,new LinearLayout.LayoutParams(-1,0,1));
        shelf=new LinearLayout(this);shelf.setOrientation(LinearLayout.VERTICAL);shelf.setPadding(dp(16),dp(10),dp(16),dp(18));store.addView(shelf);
        pending=getPreferences(0).getString("pending",null);
        if(state==null || web.restoreState(state)==null)web.loadUrl(SITE);
        updatesOnly = UpdateJob.OPEN_UPDATES.equals(getIntent().getAction()) ||
            (state != null && state.getBoolean("updates"));
        showStore(updatesOnly || state==null || state.getBoolean("store",true));
        if(!inStore)refresh();
    }
    @Override protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        if (UpdateJob.OPEN_UPDATES.equals(intent.getAction())) {
            updatesOnly = true;
            downloadedOnly = installedOnly = false;
            searchText = "";
            showStore(true);
            store.scrollTo(0, 0);
        }
    }
    void updateSettings() {
        boolean enabled = UpdateJob.enabled(this);
        new AlertDialog.Builder(this)
            .setTitle("Automatic updates")
            .setMessage("AfroSoftware can check for and download updates for your installed apps on Wi-Fi or another unmetered connection. Android asks you to confirm installation.")
            .setPositiveButton(enabled ? "Turn off downloads" : "Turn on downloads",
                (dialog, which) -> UpdateJob.setEnabled(this, !enabled))
            .setNeutralButton("Notifications", (dialog, which) -> {
                if (Build.VERSION.SDK_INT >= 33 &&
                        checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                    requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 58);
                } else {
                    startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                        .putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName()));
                }
            })
            .setNegativeButton("Done", null)
            .show();
    }
    void options(View anchor){
        PopupMenu menu=new PopupMenu(this,anchor);
        for(String choice:new String[]{"Home","Software","Apps","Games","Services","Projects","Websites","Blog","Careers","Contact","Reload","Open in browser"})
            menu.getMenu().add(choice);
        menu.setOnMenuItemClickListener(item->{String s=item.getTitle().toString();
            if(s.equals("Open in browser")){external(Uri.parse(web.getUrl()==null?SITE:web.getUrl()));}
            else {showStore(false);if(s.equals("Reload"))web.reload();else web.loadUrl(SITE+(s.equals("Home")?"":s.toLowerCase(Locale.ROOT)));}
            return true;});menu.show();
    }
    void configureWebsite(){
        WebSettings s=web.getSettings();s.setJavaScriptEnabled(true);s.setDomStorageEnabled(true);s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);s.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);s.setSupportMultipleWindows(false);
        web.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView w,WebResourceRequest request){
                if(!request.isForMainFrame())return false;
                Uri u=request.getUrl();
                if("https".equals(u.getScheme()) && ("afrosoftware.com".equals(u.getHost())||"www.afrosoftware.com".equals(u.getHost()))){
                    if(u.getPath()!=null && u.getPath().startsWith("/downloads/android/")){showStore(true);return true;}
                    if(u.getPath()!=null && (u.getPath().startsWith("/workspace") || u.getPath().startsWith("/login"))){external(u);return true;}
                    return false;
                }
                external(u);return true;
            }
            @Override public void onReceivedError(WebView w,WebResourceRequest request,WebResourceError error){
                if(request.isForMainFrame())notice("Website unavailable. Use Website options to reload, or open the app store.");
            }
        });
        web.setWebChromeClient(new WebChromeClient(){
            @Override public boolean onShowFileChooser(WebView w,ValueCallback<Uri[]> cb,FileChooserParams p){
                if(selection!=null)selection.onReceiveValue(null);selection=cb;
                try{startActivityForResult(p.createIntent(),FILE);}catch(ActivityNotFoundException e){selection=null;cb.onReceiveValue(null);}
                return true;
            }
        });
        web.setDownloadListener((url,agent,disposition,mime,length)->{
            Uri uri=Uri.parse(url);
            if("afrosoftware.com".equals(uri.getHost()) && uri.getPath()!=null && uri.getPath().startsWith("/downloads/android/"))showStore(true);
            else external(uri);
        });
    }
    void external(Uri uri){
        if(!Arrays.asList("https","http","mailto","tel","geo").contains(uri.getScheme()))return;
        try{startActivity(new Intent("tel".equals(uri.getScheme())?Intent.ACTION_DIAL:Intent.ACTION_VIEW,uri));}
        catch(ActivityNotFoundException e){notice("No app is available for this link.");}
    }
    void showStore(boolean value){
        inStore=value;web.setVisibility(value?View.GONE:View.VISIBLE);store.setVisibility(value?View.VISIBLE:View.GONE);
        siteTab.setSelected(!value);storeTab.setSelected(value);
        siteTab.setTypeface(Typeface.DEFAULT,value?Typeface.NORMAL:Typeface.BOLD);
        storeTab.setTypeface(Typeface.DEFAULT,value?Typeface.BOLD:Typeface.NORMAL);
        if(value){render();if(apps.isEmpty()&&!loading)refresh();}
    }
    void accountMenu(){
        if(!inStore){
            new AlertDialog.Builder(this).setTitle("AfroSoftware")
                .setItems(new String[]{"Google account","Website options"},(d,i)->{if(i==0)signInDialog();else options(bar.getChildAt(bar.getChildCount()-1));}).show();
            return;
        }
        signInDialog();
    }
    void signInDialog(){
        if(signIn!=null&&!signIn.isDone()){
            new AlertDialog.Builder(this).setTitle("Google sign-in in progress")
                .setMessage("Complete the browser approval, then return here.")
                .setPositiveButton("OK",null).setNegativeButton("Cancel sign-in",(d,i)->signIn.cancel(true)).show();
            return;
        }
        String email=account.email();
        if(email!=null){
            new AlertDialog.Builder(this).setTitle("AfroSoftware account").setMessage(email)
                .setNegativeButton("Close",null).setPositiveButton("Sign out",(d,i)->accountWorker.submit(()->{
                    try{account.disconnect();runOnUiThread(()->notice("Signed out."));}
                    catch(Exception e){runOnUiThread(()->notice("Could not sign out. Check your connection."));}
                })).show();
            return;
        }
        signIn=accountWorker.submit(()->{
            try{
                SuiteAccount.Grant grant=account.begin();
                runOnUiThread(()->{
                    if(!isDestroyed()) new AlertDialog.Builder(this).setTitle("Continue with Google")
                        .setMessage("Confirm this code in your browser: "+grant.userCode)
                        .setPositiveButton("Open browser",(d,i)->external(Uri.parse(grant.browserUrl())))
                        .setNegativeButton("Cancel",(d,i)->signIn.cancel(true)).show();
                });
                String verified=account.waitForApproval(grant);
                runOnUiThread(()->{if(!isDestroyed()){message="Signed in as "+verified;if(inStore)render();notice(message);}});
            }catch(InterruptedException canceled){Thread.currentThread().interrupt();}
            catch(Exception e){runOnUiThread(()->{if(!isDestroyed())notice("Google sign-in could not finish. Try again from Account.");});}
        });
    }
    String message="Loading the app catalog…";
    void refresh(){
        if(loading||busy)return;loading=true;
        worker.submit(()->{
            List<Catalog.App> found;String result;
            try{found=catalog.refresh();result="Signed catalog checked at "+android.text.format.DateFormat.getTimeFormat(this).format(new Date())+".";}
            catch(Exception network){
                android.util.Log.w("AfroSoftwareCatalog", "Could not refresh the signed catalog", network);
                try{found=catalog.cached();result="Showing the last verified catalog. Reconnect to download apps.";}
                catch(Exception empty){found=Collections.emptyList();result="Could not load the app catalog. Check your connection and tap Refresh.";}
            }
            final List<Catalog.App> next=found;final String text=result;
            runOnUiThread(()->{
                if(isDestroyed())return;apps=next;loading=false;message=text;
                for(Catalog.App app:apps)if(app.id.equals(pending)){
                    PackageInfo info=installed(app.id);
                    if(info!=null&&info.getLongVersionCode()>=app.code)remember(null);
                    break;
                }
                if(inStore)render();
            });
        });
    }
    PackageInfo installed(String id){
        return catalog.installed(id);
    }
    String size(long bytes){return bytes<1_000_000 ? Math.round(bytes/1000.0)+" KB" : String.format(Locale.getDefault(),"%.1f MB",bytes/1000000.0);}
    void render(){
        shelf.removeAllViews();
        TextView hero=label(shelf,"AfroSoftware\nApps for Android",28,true);
        hero.setTextColor(Color.WHITE);
        hero.setPadding(dp(18),dp(16),dp(18),dp(16));
        hero.setBackground(surface("#153C35",18));
        LinearLayout head=new LinearLayout(this);head.setGravity(Gravity.CENTER_VERTICAL);shelf.addView(head);
        TextView title=label(head,"App store",29,true);title.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));
        reload=action(head,"Refresh",this::refresh);reload.setEnabled(!busy&&!loading);
        status=label(shelf,message,14,false);
        EditText search=new EditText(this);search.setSingleLine();search.setHint("Search the app catalog");search.setText(searchText);shelf.addView(search);
        search.setImeOptions(android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH);
        search.setOnEditorActionListener((v,actionId,event)->{
            searchText=search.getText().toString().trim();
            android.view.inputmethod.InputMethodManager keyboard=getSystemService(android.view.inputmethod.InputMethodManager.class);
            if(keyboard!=null)keyboard.hideSoftInputFromWindow(v.getWindowToken(),0);
            v.clearFocus();
            render();
            return true;
        });
        HorizontalScrollView filters=new HorizontalScrollView(this);filters.setHorizontalScrollBarEnabled(false);shelf.addView(filters);
        LinearLayout controls=new LinearLayout(this);controls.setGravity(Gravity.CENTER_VERTICAL);filters.addView(controls);
        action(controls,"All apps",()->{ updatesOnly=downloadedOnly=installedOnly=false;searchText="";render();});
        action(controls,installedOnly?"Installed ✓":"Installed",()->{installedOnly=!installedOnly;downloadedOnly=updatesOnly=false;render();});
        action(controls,updatesOnly?"Updates ✓":"Updates",()->{updatesOnly=!updatesOnly;downloadedOnly=installedOnly=false;render();});
        action(controls,downloadedOnly?"Downloads ✓":"Downloads",()->{downloadedOnly=!downloadedOnly;updatesOnly=installedOnly=false;render();});
        action(controls,"Update settings",this::updateSettings);
        Intent sync=getPackageManager().getLaunchIntentForPackage(DESKSYNC);
        if(sync!=null)action(controls,"Open DeskSync",()->startActivity(sync));
        progress=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);shelf.addView(progress);progress.setVisibility(busy?View.VISIBLE:View.GONE);
        List<Catalog.App> queued=new ArrayList<>();
        for(Catalog.App app:apps){
            PackageInfo info=installed(app.id);
            if(info!=null&&info.getLongVersionCode()<app.code&&app.supported()&&!catalog.isDownloaded(app))queued.add(app);
        }
        if(!queued.isEmpty())action(shelf,"Download "+queued.size()+" "+(queued.size()==1?"update":"updates"),()->downloadUpdates(queued)).setEnabled(!busy);
        int visible=0;
        for(Catalog.App app:apps){
            PackageInfo info=installed(app.id);boolean current=info!=null&&info.getLongVersionCode()>=app.code;
            boolean saved=catalog.isDownloaded(app);
            if((updatesOnly&&(info==null||current||!app.supported()))||(downloadedOnly&&!saved)||(installedOnly&&info==null))continue;
            if(!searchText.isEmpty() && !(app.name+" "+app.description).toLowerCase(Locale.ROOT).contains(searchText.toLowerCase(Locale.ROOT)))continue;
            visible++;
            LinearLayout card=new LinearLayout(this);card.setOrientation(LinearLayout.VERTICAL);
            card.setPadding(dp(14),dp(10),dp(14),dp(10));card.setBackground(surface("#FFFFFF",14));
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);lp.setMargins(0,dp(8),0,0);shelf.addView(card,lp);
            LinearLayout heading=new LinearLayout(this);heading.setGravity(Gravity.CENTER_VERTICAL);card.addView(heading);
            ImageView logo=new ImageView(this);
            int drawable=getResources().getIdentifier("icon_"+app.id.replace('.','_'),"drawable",getPackageName());
            if (drawable != 0) {
                logo.setImageResource(drawable);
            } else if (info != null && info.applicationInfo != null) {
                logo.setImageDrawable(info.applicationInfo.loadIcon(getPackageManager()));
            } else {
                logo.setImageResource(R.drawable.app_icon);
            }
            LinearLayout.LayoutParams iconBounds=new LinearLayout.LayoutParams(dp(36),dp(36));iconBounds.setMarginEnd(dp(10));
            heading.addView(logo,iconBounds);label(heading,app.name,20,true);label(card,app.description,15,false);
            label(card,"Available "+app.version+(info==null?"":"  ·  Installed "+info.versionName)+"  ·  "+size(app.bytes),13,false);
            String compatibility = app.compatibilityError();
            if(compatibility != null)label(card,compatibility,14,true);
            if(saved)label(card,"APK ready in Downloads",13,true);
            boolean resume=app.id.equals(pending)&&!current;
            String button=current?(app.id.equals(getPackageName())?"Up to date":"Open"):(resume?"Continue installation":info==null?"Install":"Update");
            String primary = current || saved || resume ? button : "Download & " + button.toLowerCase(Locale.ROOT);
            Button b=action(card,primary,()->{
                if(current){Intent open=getPackageManager().getLaunchIntentForPackage(app.id);if(open!=null)startActivity(open);else notice("This package has no launcher.");}
                else install(app);
            });b.setContentDescription(button+" "+app.name);b.setEnabled(!busy && (current||app.supported()) && !(current&&app.id.equals(getPackageName())));
            HorizontalScrollView actionsScroll=new HorizontalScrollView(this);actionsScroll.setHorizontalScrollBarEnabled(false);card.addView(actionsScroll);
            LinearLayout actions=new LinearLayout(this);actionsScroll.addView(actions);
            action(actions,saved?"Save APK as…":"Download APK",()->downloadOnly(app,saved)).setEnabled(!busy&&app.supported());
            if(saved && current) action(actions,"Reinstall",()->install(app)).setEnabled(!busy&&app.supported());
            if(info!=null && !app.id.equals(getPackageName())) action(actions,"Manage app",()->manage(app)).setEnabled(!busy);
            if(app.hasSite())action(actions,"Website",()->external(Uri.parse(app.site)));
        }
        if(updatesOnly && visible==0 && !loading)label(shelf,"No installed apps have an update in the current catalog.",14,false);
        else if(visible==0&&!loading&&(installedOnly||downloadedOnly||!searchText.isEmpty()))label(shelf,"No apps match this view.",14,false);
        if(!updatesOnly&&!downloadedOnly&&!installedOnly&&searchText.isEmpty()){
            label(shelf,"Web apps",20,true);
            action(shelf,"Open Foodlog",()->external(Uri.parse("https://foodlog.xyz/app")));
            action(shelf,"Open Todo LifeMan",()->external(Uri.parse("https://todo.lifeman.xyz/everything")));
        }
    }
    GradientDrawable surface(String color,int radius){
        GradientDrawable drawable=new GradientDrawable();
        drawable.setColor(Color.parseColor(color));drawable.setCornerRadius(dp(radius));return drawable;
    }
    void manage(Catalog.App app){
        Uri uri=Uri.parse("package:"+app.id);
        new AlertDialog.Builder(this).setTitle(app.name)
            .setMessage("Android app settings include Force stop. Uninstalling can remove local app data. Use Update to keep it.")
            .setNeutralButton("Cancel",null)
            .setPositiveButton("App settings",(d,i)->startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,uri)))
            .setNegativeButton("Uninstall",(d,i)->{
                try{startActivity(new Intent(Intent.ACTION_DELETE,uri));}
                catch(ActivityNotFoundException e){notice("Use Android app settings to uninstall.");}
            }).show();
    }
    void downloadOnly(Catalog.App app,boolean saveAs){
        if(busy)return;
        busy=true;message="Verifying APK for "+app.name;render();
        worker.submit(()->{
            try{
                File file=catalog.download(app,this::downloadProgress);
                runOnUiThread(()->{
                    if(isDestroyed())return;
                    busy=false;message=app.name+" "+app.version+" is ready in Downloads.";render();
                    if(saveAs){
                        export=file;
                        Intent picker=new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("application/vnd.android.package-archive")
                            .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,app.name+"-"+app.version+".apk");
                        try{startActivityForResult(picker,SAVE);}catch(ActivityNotFoundException noPicker){notice("Android file picker is unavailable.");}
                    }
                });
            }catch(Exception e){runOnUiThread(()->{if(!isDestroyed())failed("Could not download "+app.name+". "+e.getMessage());});}
        });
    }
    void downloadProgress(int percent){runOnUiThread(()->{if(!isDestroyed()&&progress!=null)progress.setProgress(percent);});}
    void downloadUpdates(List<Catalog.App> queue){
        if(busy)return;
        busy=true;message="Downloading verified updates…";render();
        worker.submit(()->{
            int complete=0;
            for(Catalog.App app:queue){
                if(Thread.currentThread().isInterrupted())return;
                try{catalog.download(app,this::downloadProgress);complete++;}
                catch(Exception e){if(Thread.currentThread().isInterrupted())return;}
            }
            int ready=complete;
            runOnUiThread(()->{
                if(isDestroyed())return;
                busy=false;
                message=ready+" of "+queue.size()+" updates saved. Choose Update on an app to install it.";
                render();
            });
        });
    }
    void remember(String id){pending=id;getPreferences(0).edit().putString("pending",id).apply();}
    void install(Catalog.App app){
        if(busy)return;
        if(!getPackageManager().canRequestPackageInstalls()){
            remember(app.id);
            new AlertDialog.Builder(this).setTitle("Allow AfroSoftware to install apps")
                .setMessage("Turn on Allow from this source. Android will ask you to confirm the installation.")
                .setNegativeButton("Cancel",(d,w)->{remember(null);render();}).setPositiveButton("Open settings",(d,w)->{
                    try{startActivityForResult(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,Uri.parse("package:"+getPackageName())),SOURCE);}
                    catch(ActivityNotFoundException e){notice("Open Settings → Install unknown apps and choose AfroSoftware.");}
                }).show();return;
        }
        remember(app.id);busy=true;message=(catalog.isDownloaded(app)?"Verifying ":"Downloading ")+app.name;render();
        worker.submit(()->{
            try{
                File file=catalog.download(app,this::downloadProgress);
                runOnUiThread(()->{if(isDestroyed())return;busy=false;
                    Uri uri=FileProvider.getUriForFile(this,getPackageName()+".installers",file);
                    Intent prompt=new Intent(Intent.ACTION_VIEW).setDataAndType(uri,"application/vnd.android.package-archive")
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    prompt.putExtra(Intent.EXTRA_RETURN_RESULT, true);
                    prompt.setClipData(ClipData.newRawUri("Verified APK",uri));
                    try{
                        message="Confirm "+app.name+" in the Android installer.";render();
                        if(getPackageName().equals(app.id)){
                            // Android replaces this process. The system installer must own its task.
                            prompt.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                            startActivity(prompt);
                        }else{
                            startActivityForResult(prompt,INSTALL);
                        }
                    }
                    catch(ActivityNotFoundException e){failed("Android's package installer is unavailable.");}
                });
            }catch(Exception e){runOnUiThread(()->{if(!isDestroyed())failed("Could not install "+app.name+". "+e.getMessage());});}
        });
    }
    void failed(String text){busy=false;message=text;render();}
    @Override protected void onActivityResult(int req,int result,Intent data){
        super.onActivityResult(req,result,data);
        if(req==FILE && selection!=null){selection.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(result,data));selection=null;}
        if(req==SOURCE && getPackageManager().canRequestPackageInstalls()){
            for(Catalog.App app:apps)if(app.id.equals(pending)){install(app);break;}
        }
        if(req==INSTALL){
            for (Catalog.App app : apps) {
                if (!app.id.equals(pending)) continue;
                PackageInfo info = installed(app.id);
                message = info != null && info.getLongVersionCode() >= app.code
                    ? app.name + " " + info.versionName + " is installed."
                    : app.name + " installation did not finish. The APK is ready to retry.";
                break;
            }
            remember(null);
            render();
        }
        if(req==SAVE&&result==RESULT_OK&&data!=null&&data.getData()!=null&&export!=null){
            File input=export;Uri target=data.getData();export=null;
            worker.submit(()->{
                try(FileInputStream stream=new FileInputStream(input);OutputStream out=getContentResolver().openOutputStream(target,"wt")){
                    if(out==null)throw new java.io.IOException("No output file");
                    byte[] bytes=new byte[64*1024];int n;while((n=stream.read(bytes))!=-1)out.write(bytes,0,n);
                    runOnUiThread(()->notice("APK saved."));
                }catch(Exception e){runOnUiThread(()->notice("Could not save the APK."));}
            });
        }
    }
    @Override protected void onResume(){super.onResume();if(inStore && !busy && shelf!=null)render();}
    @Override public void onBackPressed(){if(inStore)showStore(false);else if(web.canGoBack())web.goBack();else super.onBackPressed();}
    @Override protected void onSaveInstanceState(Bundle state){super.onSaveInstanceState(state);web.saveState(state);state.putBoolean("store",inStore);state.putBoolean("updates",updatesOnly);}
    @Override protected void onDestroy(){worker.shutdownNow();accountWorker.shutdownNow();if(selection!=null)selection.onReceiveValue(null);web.destroy();super.onDestroy();}
}
