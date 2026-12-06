package com.afrosoftware.suite;

import android.content.Context;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.util.AtomicFile;
import android.util.Base64;
import org.json.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.spec.X509EncodedKeySpec;
import java.util.*;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.locks.ReentrantLock;

final class Catalog {
    static final String FEED="https://afrosoftware.com/downloads/android/catalog.json";
    static final int MAX_CATALOG=256*1024;
    private static final Object CATALOG_LOCK = new Object();
    private static final Map<String, ReentrantLock> DOWNLOAD_LOCKS = new ConcurrentHashMap<>();
    static final class App {
        final String name, id, version, description, url, hash, signer, site;
        final long code, bytes;
        final int minSdk;
        final List<String> abis = new ArrayList<>();
        App(JSONObject row) throws JSONException {
            name=row.getString("name"); id=row.getString("package"); version=row.getString("version");
            code=row.getLong("code"); description=row.getString("description"); bytes=row.getLong("bytes");
            hash=row.getString("sha256"); signer=row.getString("certificate"); url=row.getString("url");
            minSdk=row.optInt("minSdk", 1);
            site=row.optString("site", "");
            JSONArray architectures = row.optJSONArray("abis");
            if (architectures != null) {
                for (int i = 0; i < architectures.length(); i++) abis.add(architectures.getString(i));
            }
            Uri uri=Uri.parse(url);
            if(!id.matches("[a-zA-Z][a-zA-Z0-9_]*(\\.[a-zA-Z][a-zA-Z0-9_]*)+") || code<1 ||
               bytes<1 || bytes>500_000_000L || !hash.matches("[0-9a-f]{64}") || !signer.matches("[0-9a-f]{64}") ||
               minSdk<1 || minSdk>1000 || !allowedDownload(uri))throw new JSONException("Invalid Android release");
        }
        String compatibilityError() {
            if (Build.VERSION.SDK_INT < minSdk) return "Requires Android API " + minSdk + " or later.";
            if (!abis.isEmpty() && Collections.disjoint(abis, Arrays.asList(Build.SUPPORTED_ABIS))) {
                return "This APK is unavailable for your device's processor.";
            }
            return null;
        }
        boolean supported() { return compatibilityError() == null; }
        boolean hasSite() { Uri link=Uri.parse(site);return "https".equals(link.getScheme())&&link.getHost()!=null&&link.getUserInfo()==null; }
    }
    static boolean allowedDownload(Uri uri) {
        String path = uri.getPath();
        return "https".equals(uri.getScheme()) && "afrosoftware.com".equals(uri.getEncodedAuthority()) &&
            path != null && path.matches("/downloads/android/[a-zA-Z0-9_./-]+\\.apk") &&
            Arrays.stream(path.split("/")).noneMatch(segment -> segment.equals(".") || segment.equals(".."));
    }
    final Context context;
    final AtomicFile cache;
    Catalog(Context context) {
        this.context = context.getApplicationContext();
        cache = new AtomicFile(new File(context.getFilesDir(), "android-catalog.json"));
    }
    PackageInfo installed(String id) {
        try { return context.getPackageManager().getPackageInfo(id, 0); }
        catch (PackageManager.NameNotFoundException missing) { return null; }
    }
    static byte[] read(InputStream stream,int limit) throws IOException {
        try(InputStream in=stream; ByteArrayOutputStream out=new ByteArrayOutputStream()) {
            byte[] buf=new byte[8192]; int n;
            while((n=in.read(buf))!=-1){ if(out.size()+n>limit)throw new IOException("Response too large");out.write(buf,0,n); }
            return out.toByteArray();
        }
    }
    List<App> verify(byte[] data) throws Exception {
        JSONObject envelope=new JSONObject(new String(data,StandardCharsets.UTF_8));
        byte[] payload=Base64.decode(envelope.getString("payload"),Base64.DEFAULT);
        String pem=new String(read(context.getAssets().open("release-public.pem"),8192),StandardCharsets.US_ASCII)
                .replace("-----BEGIN PUBLIC KEY-----","").replace("-----END PUBLIC KEY-----","");
        Signature signature=Signature.getInstance("SHA256withRSA");
        signature.initVerify(KeyFactory.getInstance("RSA").generatePublic(new X509EncodedKeySpec(Base64.decode(pem,Base64.DEFAULT))));
        signature.update(payload);
        if(!signature.verify(Base64.decode(envelope.getString("signature"),Base64.DEFAULT)))throw new IOException("Catalog signature does not match");
        JSONObject channel=new JSONObject(new String(payload,StandardCharsets.UTF_8));
        if(!"afrosoftware-android-v1".equals(channel.getString("channel")))throw new IOException("Unexpected catalog");
        JSONArray array=channel.getJSONArray("apps"); List<App> apps=new ArrayList<>(); Set<String> ids=new HashSet<>();
        for(int i=0;i<array.length();i++){App app=new App(array.getJSONObject(i));if(!ids.add(app.id))throw new IOException("Duplicate package");apps.add(app);}
        return apps;
    }
    List<App> cached() throws Exception {
        synchronized (CATALOG_LOCK) { return verify(read(cache.openRead(), MAX_CATALOG)); }
    }
    static HttpURLConnection open(String url) throws IOException {
        HttpURLConnection c=(HttpURLConnection)new URL(url).openConnection();
        c.setConnectTimeout(15000); c.setReadTimeout(30000); c.setUseCaches(false); c.setInstanceFollowRedirects(false);
        if(c.getResponseCode()!=200){int code=c.getResponseCode();c.disconnect();throw new IOException("Download returned "+code);}
        return c;
    }
    List<App> refresh() throws Exception {
        synchronized (CATALOG_LOCK) {
            HttpURLConnection c=open(FEED); byte[] bytes;
            try{bytes=read(c.getInputStream(),MAX_CATALOG);}finally{c.disconnect();}
            List<App> apps=verify(bytes); FileOutputStream out=cache.startWrite();
            try{out.write(bytes);cache.finishWrite(out);}catch(IOException e){cache.failWrite(out);throw e;}
            return apps;
        }
    }
    static String hex(byte[] bytes) {
        StringBuilder b=new StringBuilder(bytes.length*2);
        for(byte x:bytes)b.append(Character.forDigit((x>>4)&15,16)).append(Character.forDigit(x&15,16));
        return b.toString();
    }
    File destination(App app) throws IOException {
        File downloadRoot=context.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
        File dir=new File(downloadRoot==null ? context.getFilesDir() : downloadRoot,"packages");
        if (!dir.mkdirs() && !dir.isDirectory()) throw new IOException("Cannot prepare download folder");
        String name = app.id+"-"+app.code+"-"+app.hash.substring(0,12)+".apk";
        return new File(dir,name);
    }
    boolean isDownloaded(App app) {
        try { File path=destination(app); return path.isFile() && path.length()==app.bytes; }
        catch (IOException unavailable) { return false; }
    }
    void validate(App app,File file) throws Exception {
        if(file.length()!=app.bytes)throw new IOException("Incomplete download");
        MessageDigest sha=MessageDigest.getInstance("SHA-256");byte[] b=new byte[65536];
        try (InputStream in = new FileInputStream(file)) {
            int n;
            while ((n = in.read(b)) != -1) {
                if (Thread.currentThread().isInterrupted()) throw new InterruptedIOException("Download canceled");
                sha.update(b, 0, n);
            }
        }
        if(!hex(sha.digest()).equals(app.hash))throw new IOException("Download checksum mismatch");
        // Android 10 only collects archive certificates when GET_SIGNATURES is present.
        int flags = PackageManager.GET_SIGNATURES | PackageManager.GET_SIGNING_CERTIFICATES;
        PackageInfo info=context.getPackageManager().getPackageArchiveInfo(file.getPath(),flags);
        if(info==null || !app.id.equals(info.packageName) || app.code!=info.getLongVersionCode() ||
            !app.version.equals(info.versionName))
            throw new IOException("Android package or version does not match the release");
        android.content.pm.Signature[] signatures=info.signingInfo==null?null:info.signingInfo.getApkContentsSigners();
        if(signatures==null || signatures.length!=1 || !hex(sha.digest(signatures[0].toByteArray())).equals(app.signer))
            throw new IOException("APK publisher does not match the release");
    }
    interface Progress {void set(int percent);}
    File download(App app, Progress progress) throws Exception {
        String compatibility = app.compatibilityError();
        if (compatibility != null) throw new IOException(compatibility);
        ReentrantLock lock = DOWNLOAD_LOCKS.computeIfAbsent(app.id, id -> new ReentrantLock());
        lock.lockInterruptibly();
        try { return downloadLocked(app, progress); }
        finally { lock.unlock(); }
    }
    private File downloadLocked(App app, Progress progress) throws Exception {
        File file=destination(app);
        if(file.exists()){
            try{validate(app,file);return file;}
            catch (InterruptedIOException canceled) { throw canceled; }
            catch(Exception bad){if(!file.delete())throw bad;}
        }
        File part=File.createTempFile("download-",".partial.apk",file.getParentFile());
        try{
            HttpURLConnection c=open(app.url); long count=0;int previous=-1;
            try(InputStream in=c.getInputStream();OutputStream out=new FileOutputStream(part)){
                byte[] buf=new byte[65536];int n;
                while((n=in.read(buf))!=-1){
                    if(Thread.currentThread().isInterrupted())throw new InterruptedIOException("Download canceled");
                    count+=n;if(count>app.bytes)throw new IOException("Unexpected package length");out.write(buf,0,n);
                    int percent=(int)(100*count/app.bytes);if(percent!=previous){previous=percent;progress.set(percent);}
                }
            }finally{c.disconnect();}
            if(count!=app.bytes)throw new IOException("Could not stage complete download");
            validate(app,part);
            if(!part.renameTo(file))throw new IOException("Could not save verified APK");
            return file;
        }finally{part.delete();}
    }
}
