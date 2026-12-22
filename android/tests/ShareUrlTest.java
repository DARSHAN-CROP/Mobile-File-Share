package com.localshare.companion;

public class ShareUrlTest {
    private static int count;
    private static void check(boolean value, String name) {
        if (!value) throw new AssertionError(name);
        count++; System.out.println("PASS " + name);
    }
    public static void main(String[] args) {
        String token = String.join("", java.util.Collections.nCopies(64, "a"));
        String path = "/" + token + "/";
        ShareUrl url = ShareUrl.parse("http://192.168.1.20:8000" + path);
        check(url != null, "private address accepted");
        check(url.allows("http://192.168.1.20:8000" + path + "?mode=zip"), "same link query accepted");
        check(ShareUrl.parse("http://10.0.0.1:8000" + path) != null, "10 network");
        check(ShareUrl.parse("http://172.16.0.1:8000" + path) != null, "172 private network");
        for (String address : new String[] {"8.8.8.8", "172.32.0.1", "127.0.0.1", "localhost", "192.168.01.1", "192.168.1.999"})
            check(ShareUrl.parse("http://" + address + ":8000" + path) == null, "reject " + address);
        check(!url.allows("http://192.168.1.21:8000" + path), "other host rejected");
        check(!url.allows("http://192.168.1.20:8001" + path), "other port rejected");
        check(!url.allows("http://192.168.1.20:8000/" + token.substring(1) + "/"), "other token rejected");
        check(ShareUrl.parse("https://192.168.1.20:8000" + path) == null, "wrong scheme rejected");
        check(ShareUrl.parse("http://user@192.168.1.20:8000" + path) == null, "userinfo rejected");
        check(!url.allows("http://192.168.1.20:8000" + path + "../outside"), "path escape rejected");
        check(!url.allows("http://192.168.1.20:8000" + path + "#fragment"), "fragment rejected");
        System.out.println(count + " checks passed.");
    }
}
