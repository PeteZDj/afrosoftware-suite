package com.afrosoftware.suite;

import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Bundle;
import android.provider.Settings;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import androidx.core.content.FileProvider;
import java.io.File;
import java.util.*;
import java.util.concurrent.*;

public class MainActivity extends Screen {
    static final String SITE="https://afrosoftware.com/";
    static final int FILE=54, SOURCE=55, INSTALL=56;
    static final String DESKSYNC="com.afrosoftware.desksync";
    final ExecutorService worker=Executors.newSingleThreadExecutor();
    Catalog catalog;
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
    boolean updatesOnly;
    @Override public void onCreate(Bundle state){
        super.onCreate(state);setup();catalog=new Catalog(this);
        bar=new LinearLayout(this);bar.setGravity(Gravity.CENTER_VERTICAL);bar.setBackgroundColor(Color.WHITE);
        bar.setPadding(dp(8),0,dp(6),0);root.addView(bar);
        ImageView mark=new ImageView(this);mark.setImageResource(R.drawable.app_icon);mark.setContentDescription("AfroSoftware");
        bar.addView(mark,new LinearLayout.LayoutParams(dp(38),dp(38)));
        siteTab=action(bar,"Website",()->showStore(false));storeTab=action(bar,"App store",()->showStore(true));
        bar.addView(new View(this),new LinearLayout.LayoutParams(0,1,1));
        Button menu=action(bar,"⋮",()->{});menu.setMinWidth(0);menu.setMinimumWidth(0);menu.setContentDescription("Website options");menu.setOnClickListener(v->options(v));
        web=new WebView(this);root.addView(web,new LinearLayout.LayoutParams(-1,0,1));
        configureWebsite();
        store=new ScrollView(this);root.addView(store,new LinearLayout.LayoutParams(-1,0,1));
        shelf=new LinearLayout(this);shelf.setOrientation(LinearLayout.VERTICAL);shelf.setPadding(dp(16),dp(10),dp(16),dp(18));store.addView(shelf);
        pending=getPreferences(0).getString("pending",null);
        if(state==null || web.restoreState(state)==null)web.loadUrl(SITE);
        showStore(state!=null?state.getBoolean("store"):pending!=null);
        if(!inStore)refresh();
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
    String message="Loading the app catalog…";
    void refresh(){
        if(loading||busy)return;loading=true;
        worker.submit(()->{
            List<Catalog.App> found;String result;
            try{found=catalog.refresh();result="Signed catalog checked at "+android.text.format.DateFormat.getTimeFormat(this).format(new Date())+".";}
            catch(Exception network){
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
        try{return getPackageManager().getPackageInfo(id,0);}catch(PackageManager.NameNotFoundException missing){return null;}
    }
    String size(long bytes){return bytes<1_000_000 ? Math.round(bytes/1000.0)+" KB" : String.format(Locale.getDefault(),"%.1f MB",bytes/1000000.0);}
    void render(){
        shelf.removeAllViews();
        LinearLayout head=new LinearLayout(this);head.setGravity(Gravity.CENTER_VERTICAL);shelf.addView(head);
        TextView title=label(head,"App store",29,true);title.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));
        reload=action(head,"Refresh",this::refresh);reload.setEnabled(!busy&&!loading);
        status=label(shelf,message,14,false);
        LinearLayout controls=new LinearLayout(this);controls.setGravity(Gravity.CENTER_VERTICAL);shelf.addView(controls);
        CheckBox updates=new CheckBox(this);updates.setText("Updates only");updates.setChecked(updatesOnly);controls.addView(updates);
        updates.setOnCheckedChangeListener((button,checked)->{updatesOnly=checked;render();});
        Intent sync=getPackageManager().getLaunchIntentForPackage(DESKSYNC);
        if(sync!=null)action(controls,"Open DeskSync",()->startActivity(sync));
        progress=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);shelf.addView(progress);progress.setVisibility(busy?View.VISIBLE:View.GONE);
        int visible=0;
        for(Catalog.App app:apps){
            PackageInfo info=installed(app.id);boolean current=info!=null&&info.getLongVersionCode()>=app.code;
            if(updatesOnly && (info==null||current))continue;
            visible++;
            LinearLayout card=new LinearLayout(this);card.setOrientation(LinearLayout.VERTICAL);
            card.setPadding(dp(14),dp(10),dp(14),dp(10));card.setBackgroundColor(Color.WHITE);
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);lp.setMargins(0,dp(8),0,0);shelf.addView(card,lp);
            LinearLayout heading=new LinearLayout(this);heading.setGravity(Gravity.CENTER_VERTICAL);card.addView(heading);
            ImageView logo=new ImageView(this);
            int drawable=getResources().getIdentifier("icon_"+app.id.replace('.','_'),"drawable",getPackageName());
            logo.setImageResource(drawable==0?R.drawable.app_icon:drawable);
            LinearLayout.LayoutParams iconBounds=new LinearLayout.LayoutParams(dp(36),dp(36));iconBounds.setMarginEnd(dp(10));
            heading.addView(logo,iconBounds);label(heading,app.name,20,true);label(card,app.description,15,false);
            label(card,(info==null?"Version "+app.version:("Installed "+info.versionName+(current?"":"  ·  Update "+app.version)))+"  ·  "+size(app.bytes),13,false);
            boolean resume=app.id.equals(pending)&&!current;
            String button=current?(app.id.equals(getPackageName())?"Up to date":"Open"):(resume?"Continue installation":info==null?"Install":"Update");
            Button b=action(card,button,()->{
                if(current){Intent open=getPackageManager().getLaunchIntentForPackage(app.id);if(open!=null)startActivity(open);else notice("This package has no launcher.");}
                else install(app);
            });b.setContentDescription(button+" "+app.name);b.setEnabled(!busy && !(current&&app.id.equals(getPackageName())));
        }
        if(updatesOnly && visible==0 && !loading)label(shelf,"No installed apps have an update in the current catalog.",14,false);
        if(!updatesOnly){
            label(shelf,"Web apps",20,true);
            action(shelf,"Open Foodlog",()->external(Uri.parse("https://foodlog.xyz/app")));
            action(shelf,"Open Todo LifeMan",()->external(Uri.parse("https://todo.lifeman.xyz/everything")));
        }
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
        remember(app.id);busy=true;message="Downloading "+app.name;render();
        worker.submit(()->{
            try{
                File file=catalog.download(app,pc->runOnUiThread(()->{if(!isDestroyed()&&progress!=null){progress.setProgress(pc);}}));
                runOnUiThread(()->{if(isDestroyed())return;busy=false;
                    Uri uri=FileProvider.getUriForFile(this,getPackageName()+".installers",file);
                    Intent prompt=new Intent(Intent.ACTION_VIEW).setDataAndType(uri,"application/vnd.android.package-archive")
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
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
        if(req==INSTALL){remember(null);message="Apps and updates from AfroSoftware.";render();}
    }
    @Override protected void onResume(){super.onResume();if(inStore && !busy && shelf!=null)render();}
    @Override public void onBackPressed(){if(inStore)showStore(false);else if(web.canGoBack())web.goBack();else super.onBackPressed();}
    @Override protected void onSaveInstanceState(Bundle state){super.onSaveInstanceState(state);web.saveState(state);state.putBoolean("store",inStore);}
    @Override protected void onDestroy(){worker.shutdownNow();if(selection!=null)selection.onReceiveValue(null);web.destroy();super.onDestroy();}
}
