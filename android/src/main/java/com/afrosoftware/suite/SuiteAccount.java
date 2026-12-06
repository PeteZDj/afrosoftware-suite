package com.afrosoftware.suite;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;
import org.json.JSONObject;

final class SuiteAccount {
    private static final String HOST = "https://afrosoftware.com";
    private static final String API = HOST + "/api/suite/android/account/";
    private static final String KEY_NAME = "afrosoftware.suite.account";
    private final SharedPreferences prefs;

    SuiteAccount(Context context) {
        prefs = context.getSharedPreferences("suite-account", Context.MODE_PRIVATE);
    }

    static final class Grant {
        final String userCode, deviceCode;
        final int interval;
        Grant(JSONObject result) throws Exception {
            userCode = result.getString("user_code");
            deviceCode = result.getString("device_code");
            interval = Math.max(5, Math.min(30, result.optInt("interval", 5)));
            if (!userCode.matches("[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}") ||
                !deviceCode.matches("[a-zA-Z0-9_-]{43}")) throw new IOException("Invalid approval code.");
        }
        String browserUrl() { return HOST + "/suite-connect.html?user_code=" + userCode; }
    }

    private static JSONObject request(String route, String method, JSONObject body, String token) throws Exception {
        HttpURLConnection connection = (HttpURLConnection) new URL(API + route).openConnection();
        connection.setRequestMethod(method);
        connection.setConnectTimeout(12000);
        connection.setReadTimeout(15000);
        connection.setInstanceFollowRedirects(false);
        connection.setUseCaches(false);
        if (token != null) connection.setRequestProperty("Authorization", "Bearer " + token);
        try {
            if (body != null) {
                connection.setDoOutput(true);
                connection.setRequestProperty("Content-Type", "application/json");
                try (OutputStream output = connection.getOutputStream()) {
                    output.write(body.toString().getBytes(StandardCharsets.UTF_8));
                }
            }
            int status = connection.getResponseCode();
            if (status == 204) return new JSONObject();
            if (status != 200 && !"token".equals(route))
                throw new IOException("The sign-in service returned "+status+".");
            InputStream input = status == 200 ? connection.getInputStream() : connection.getErrorStream();
            if (input == null) throw new IOException("The sign-in service is unavailable.");
            return new JSONObject(new String(Catalog.read(input, 16 * 1024), StandardCharsets.UTF_8));
        } finally {
            connection.disconnect();
        }
    }

    Grant begin() throws Exception { return new Grant(request("begin", "POST", new JSONObject(), null)); }

    String waitForApproval(Grant grant) throws Exception {
        long deadline = android.os.SystemClock.elapsedRealtime() + 10 * 60_000;
        int delay = grant.interval;
        while (android.os.SystemClock.elapsedRealtime() < deadline) {
            Thread.sleep(delay * 1000L);
            JSONObject result = request("token", "POST", new JSONObject().put("device_code", grant.deviceCode), null);
            String error = result.optString("error");
            if ("authorization_pending".equals(error)) continue;
            if ("slow_down".equals(error)) {
                delay = Math.min(delay + 5, 30);
                continue;
            }
            if ("expired_token".equals(error)) break;
            String token = result.optString("access_token");
            String email = result.optJSONObject("profile") == null ? "" : result.getJSONObject("profile").optString("email");
            if (!token.matches("[a-zA-Z0-9_-]{43}") || email.isEmpty())
                throw new IOException("The sign-in service could not finish. Try again.");
            long expiry = System.currentTimeMillis() + 1000L * result.getInt("expires_in");
            store(new JSONObject().put("email", email).put("token", token).put("expires", expiry));
            return email;
        }
        throw new IOException("This sign-in expired. Start again in the app.");
    }

    private SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.getKey(KEY_NAME, null) instanceof SecretKey) return (SecretKey) store.getKey(KEY_NAME, null);
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(KEY_NAME, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256).build());
        return generator.generateKey();
    }

    private void store(JSONObject session) throws Exception {
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, key());
        byte[] ciphertext = cipher.doFinal(session.toString().getBytes(StandardCharsets.UTF_8));
        prefs.edit().putString("ciphertext", Base64.encodeToString(ciphertext, Base64.NO_WRAP))
            .putString("iv", Base64.encodeToString(cipher.getIV(), Base64.NO_WRAP)).apply();
    }

    private JSONObject session() {
        String data = prefs.getString("ciphertext", null);
        if (data == null) return null;
        try {
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(128, Base64.decode(prefs.getString("iv", ""), Base64.DEFAULT)));
            JSONObject session = new JSONObject(new String(cipher.doFinal(Base64.decode(data, Base64.DEFAULT)), StandardCharsets.UTF_8));
            return session.getLong("expires") > System.currentTimeMillis() ? session : null;
        } catch (Exception unavailable) {
            return null;
        }
    }

    String email() {
        JSONObject session = session();
        return session == null ? null : session.optString("email", null);
    }

    void disconnect() throws Exception {
        JSONObject session = session();
        if (session != null) request("session", "DELETE", null, session.getString("token"));
        prefs.edit().clear().apply();
    }
}
