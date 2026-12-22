package com.localshare.companion;

import android.app.Activity;
import android.content.ContentValues;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.provider.MediaStore;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.text.InputType;
import android.util.Base64;
import android.view.Gravity;
import android.view.View;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import java.io.ByteArrayInputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.Proxy;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

public final class MainActivity extends Activity {
    private static final String KEY = "local_share_link_v1";
    private LinearLayout layout;
    private TextView heading, hint, status;
    private EditText input;
    private Button connect, forget;
    private CheckBox theme;
    private WebView browser;
    private SharedPreferences prefs;
    private String origin = "", prefix = "", saved = "";
    private volatile ShareUrl shareUrl;
    private final ExecutorService downloads = Executors.newSingleThreadExecutor();
    private boolean dark = true;

    private int dp(int n) { return (int)(n * getResources().getDisplayMetrics().density + 0.5f); }
    private int color(String c) { return Color.parseColor(c); }
    private TextView label(String text, int size) {
        TextView view = new TextView(this); view.setText(text); view.setTextSize(size);
        view.setPadding(0, dp(3), 0, dp(3)); return view;
    }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        prefs = getSharedPreferences("settings", MODE_PRIVATE);
        dark = prefs.getBoolean("dark", true);
        layout = new LinearLayout(this); layout.setOrientation(LinearLayout.VERTICAL);
        layout.setPadding(dp(16), dp(12), dp(16), dp(8));
        layout.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(dp(16) + insets.getSystemWindowInsetLeft(), dp(12) + insets.getSystemWindowInsetTop(),
                dp(16) + insets.getSystemWindowInsetRight(), dp(8) + insets.getSystemWindowInsetBottom());
            return insets;
        });
        heading = label("Mobile File Share", 24); heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        layout.addView(heading);
        hint = label("Paste the full link from your Windows app. Use trusted Wi-Fi only. HTTP is unencrypted.", 14);
        layout.addView(hint);
        theme = new CheckBox(this); theme.setText("Dark theme"); theme.setChecked(dark); layout.addView(theme);
        input = new EditText(this); input.setSingleLine(true);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        input.setHint("http://192.168.x.x:8000/private-link/");
        layout.addView(input, new LinearLayout.LayoutParams(-1, -2));
        LinearLayout buttons = new LinearLayout(this);
        connect = new Button(this); connect.setText("Save & connect");
        forget = new Button(this); forget.setText("Forget link");
        buttons.addView(connect, new LinearLayout.LayoutParams(0, -2, 1));
        buttons.addView(forget, new LinearLayout.LayoutParams(0, -2, 1));
        layout.addView(buttons);
        status = label("Not connected", 13); layout.addView(status);
        browser = new WebView(this);
        WebSettings settings = browser.getSettings();
        settings.setJavaScriptEnabled(false);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setSupportMultipleWindows(false);
        settings.setSaveFormData(false);
        browser.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                String url = request.getUrl().toString();
                if (!allowed(url) || !"GET".equals(request.getMethod())) return true;
                String mode = request.getUrl().getQueryParameter("mode");
                if ("download".equals(mode) || "zip".equals(mode)) { download(url, "zip".equals(mode)); return true; }
                return false;
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                if (!allowed(request.getUrl().toString()) || !"GET".equals(request.getMethod()))
                    return new WebResourceResponse("text/plain", "UTF-8", new ByteArrayInputStream(new byte[0]));
                return null;
            }
            @Override public void onReceivedError(WebView view, WebResourceRequest request, android.webkit.WebResourceError error) {
                if (request.isForMainFrame()) status.setText("Connection failed. Check Windows sharing and Wi-Fi.");
            }
            @Override public void onPageFinished(WebView view, String url) {
                if (allowed(url) && status.getText().toString().equals("Connecting…")) status.setText("Connected");
            }
        });
        browser.setDownloadListener((url, agent, disposition, mime, length) -> {
            if (allowed(url)) download(url, Uri.parse(url).getQueryParameter("mode") != null &&
                "zip".equals(Uri.parse(url).getQueryParameter("mode")));
        });
        layout.addView(browser, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(layout);
        theme.setOnCheckedChangeListener((button, checked) -> {
            dark = checked; prefs.edit().putBoolean("dark", dark).apply(); style();
            String current = browser.getUrl();
            if (allowed(current)) browser.loadUrl(withTheme(current));
        });
        connect.setOnClickListener(v -> {
            String candidate = input.getText().toString().trim();
            if (!configure(candidate)) { status.setText("Enter a full private IPv4 sharing URL from Windows."); return; }
            try {
                saveLink(saved); status.setText("Connecting…"); browser.loadUrl(withTheme(saved));
            } catch (Exception ex) { status.setText("Could not securely save the link."); }
        });
        forget.setOnClickListener(v -> {
            prefs.edit().remove("link").apply(); saved = origin = prefix = "";
            shareUrl = null;
            input.setText(""); browser.loadUrl("about:blank"); status.setText("Saved link removed.");
            browser.clearHistory();
        });
        style();
        try {
            String previous = readLink();
            if (configure(previous)) {
                input.setText(saved); status.setText("Connecting…"); browser.loadUrl(withTheme(saved));
            }
        } catch (Exception ignored) { status.setText("Enter your Windows sharing link."); }
    }
    private void style() {
        int bg = color(dark ? "#171A21" : "#F2F6FA");
        int fg = color(dark ? "#E7EDF6" : "#192D41");
        int surface = color(dark ? "#242933" : "#FFFFFF");
        layout.setBackgroundColor(bg); heading.setTextColor(color(dark ? "#A9D8FF" : "#203B58"));
        hint.setTextColor(fg); status.setTextColor(fg); theme.setTextColor(fg);
        input.setTextColor(fg); input.setHintTextColor(color(dark ? "#AAB8CA" : "#52677F"));
        input.setBackgroundTintList(android.content.res.ColorStateList.valueOf(fg));
        connect.setTextColor(Color.WHITE); connect.setBackgroundTintList(android.content.res.ColorStateList.valueOf(color("#2367AA")));
        forget.setTextColor(fg); forget.setBackgroundTintList(android.content.res.ColorStateList.valueOf(surface));
        getWindow().setStatusBarColor(bg); getWindow().setNavigationBarColor(bg);
        int flags = getWindow().getDecorView().getSystemUiVisibility();
        int lightFlags = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        getWindow().getDecorView().setSystemUiVisibility(dark ? flags & ~lightFlags : flags | lightFlags);
    }
    // Accept only literal private IPv4 addresses and the Windows app's 64-hex token path.
    private boolean configure(String value) {
        ShareUrl parsed = ShareUrl.parse(value);
        if (parsed == null) return false;
        origin = parsed.origin; prefix = parsed.path; saved = origin + prefix; shareUrl = parsed; return true;
    }
    private boolean allowed(String value) {
        ShareUrl current = shareUrl;
        return current != null && current.allows(value);
    }
    private String withTheme(String url) {
        Uri u = Uri.parse(url);
        Uri.Builder b = u.buildUpon().clearQuery();
        for (String key : u.getQueryParameterNames())
            if (!"theme".equals(key)) b.appendQueryParameter(key, u.getQueryParameter(key));
        return b.appendQueryParameter("theme", dark ? "dark" : "light").build().toString();
    }
    private SecretKey secret() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null);
        if (!store.containsAlias(KEY)) {
            KeyGenerator gen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
            gen.init(new KeyGenParameterSpec.Builder(KEY, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
            return gen.generateKey();
        }
        return (SecretKey)store.getKey(KEY, null);
    }
    private void saveLink(String link) throws Exception {
        Cipher c = Cipher.getInstance("AES/GCM/NoPadding"); c.init(Cipher.ENCRYPT_MODE, secret());
        byte[] data = c.doFinal(link.getBytes(StandardCharsets.UTF_8)), iv = c.getIV();
        byte[] all = new byte[1 + iv.length + data.length]; all[0] = (byte)iv.length;
        System.arraycopy(iv, 0, all, 1, iv.length); System.arraycopy(data, 0, all, 1+iv.length, data.length);
        prefs.edit().putString("link", Base64.encodeToString(all, Base64.NO_WRAP)).apply();
    }
    private String readLink() throws Exception {
        String value = prefs.getString("link", ""); if (value.isEmpty()) return "";
        byte[] all = Base64.decode(value, Base64.NO_WRAP); int n = all[0] & 255;
        if (n < 12 || n > 32 || all.length <= 1+n) throw new Exception("Invalid saved link");
        Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
        c.init(Cipher.DECRYPT_MODE, secret(), new GCMParameterSpec(128, all, 1, n));
        return new String(c.doFinal(all, 1+n, all.length-1-n), StandardCharsets.UTF_8);
    }
    private void download(String url, boolean zip) {
        if (!allowed(url)) return;
        String filename = "shared-folder.zip";
        if (!zip) {
            try {
                String p = Uri.parse(url).getQueryParameter("p");
                String rel = new String(Base64.decode(p, Base64.URL_SAFE | Base64.NO_WRAP | Base64.NO_PADDING), StandardCharsets.UTF_8);
                filename = rel.substring(rel.lastIndexOf('/') + 1).replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_");
                if (filename.isEmpty() || filename.equals(".") || filename.equals("..")) filename = "download.bin";
            } catch (Exception ex) { filename = "download.bin"; }
        }
        final String name = filename;
        status.setText("Downloading " + name);
        downloads.execute(() -> {
            Uri destination = null;
            HttpURLConnection connection = null;
            try {
                connection = (HttpURLConnection)new URL(url).openConnection(Proxy.NO_PROXY);
                connection.setInstanceFollowRedirects(false); connection.setConnectTimeout(10000); connection.setReadTimeout(30000);
                if (connection.getResponseCode() != 200) throw new Exception("Server response");
                ContentValues values = new ContentValues();
                values.put(MediaStore.Downloads.DISPLAY_NAME, name);
                values.put(MediaStore.Downloads.MIME_TYPE, zip ? "application/zip" : "application/octet-stream");
                values.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/MobileFileShare");
                values.put(MediaStore.Downloads.IS_PENDING, 1);
                destination = getContentResolver().insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
                if (destination == null) throw new Exception("Storage unavailable");
                try (InputStream in = connection.getInputStream(); OutputStream out = getContentResolver().openOutputStream(destination)) {
                    if (out == null) throw new Exception("Storage unavailable");
                    byte[] buf = new byte[65536]; int n;
                    while ((n = in.read(buf)) != -1) out.write(buf, 0, n);
                }
                ContentValues ready = new ContentValues(); ready.put(MediaStore.Downloads.IS_PENDING, 0);
                getContentResolver().update(destination, ready, null, null);
                runOnUiThread(() -> status.setText("Saved to Downloads/MobileFileShare: " + name));
            } catch (Exception ex) {
                if (destination != null) try { getContentResolver().delete(destination, null, null); } catch (Exception ignored) {}
                runOnUiThread(() -> status.setText("Download failed. Check the connection and storage."));
            } finally { if (connection != null) connection.disconnect(); }
        });
    }
    @Override public void onBackPressed() {
        if (browser != null && browser.canGoBack()) browser.goBack(); else super.onBackPressed();
    }
    @Override protected void onDestroy() {
        downloads.shutdownNow();
        if (browser != null) { layout.removeView(browser); browser.destroy(); }
        super.onDestroy();
    }
}
