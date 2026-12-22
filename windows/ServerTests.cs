using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using MobileShare;

class ServerTests {
    static int count;
    static void Check(bool condition, string name) {
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS " + name); count++;
    }
    static byte[] Request(string url, string method, out int status, out string type) {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Proxy = null; request.Method = method; request.Timeout = 5000;
        try {
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var data = new MemoryStream()) {
                status = (int)response.StatusCode; type = response.ContentType;
                response.GetResponseStream().CopyTo(data); return data.ToArray();
            }
        } catch (WebException ex) {
            using (var response = (HttpWebResponse)ex.Response) {
                if (response == null) throw;
                status = (int)response.StatusCode; type = response.ContentType; return new byte[0];
            }
        }
    }
    static string Enc(string s) {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+','-').Replace('/','_');
    }
    static int Main() {
        string root = Path.Combine(Path.GetTempPath(), "MobileShareTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            string keyFile = Path.Combine(root, "key-test", "key.dat");
            string token1 = PermanentLink.ForFolder(root, keyFile);
            string token2 = PermanentLink.ForFolder(root, keyFile);
            Check(token1 == token2 && token1.Length == 64, "permanent link key survives reload");
            Check(token1 != PermanentLink.ForFolder(Path.Combine(root, "other"), keyFile), "different folders have different links");
            using (var first = new ShareServer(root, IPAddress.Loopback, 0, token1))
                Check(new Uri(first.Url).AbsolutePath == "/" + token1 + "/", "server uses permanent token");
            using (var second = new ShareServer(root, IPAddress.Loopback, 0, token2))
                Check(new Uri(second.Url).AbsolutePath == "/" + token1 + "/", "token remains after restart");
            Directory.Delete(Path.Combine(root, "key-test"), true);
            File.WriteAllText(Path.Combine(root, "notes.txt"), "hello");
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "sub", "sample.txt"), "sample");
            File.WriteAllText(Path.Combine(root, "unsafe<script>.txt".Replace("<","").Replace(">","")), "escaped");
            File.WriteAllText(Path.Combine(root, "a&b.txt"), "escaped");
            string url;
            using (var server = new ShareServer(root, IPAddress.Loopback, 0)) {
                url = server.Url; int status; string type;
                string page = Encoding.UTF8.GetString(Request(url, "GET", out status, out type));
                Check(status == 200 && page.Contains("notes.txt") && page.Contains("sub"), "folder listing");
                Check(page.Contains("a&amp;b.txt") && !page.Contains(">a&b.txt<"), "HTML filename escaping");
                Check(page.Contains("Search this folder"), "search control");
                Check(page.Contains("<body class='dark'>") && page.Contains("Light theme"), "dark theme is default");
                Check(page.Contains("?mode=zip&amp;theme=dark"), "root ZIP link includes query");
                string light = Encoding.UTF8.GetString(Request(url + "?theme=light", "GET", out status, out type));
                Check(light.Contains("<body class='light'>") && light.Contains("Dark theme"), "light theme option");
                string nested = Encoding.UTF8.GetString(Request(url + "?p=" + Enc("sub") + "&theme=light", "GET", out status, out type));
                Check(nested.Contains("<body class='light'>") && nested.Contains("theme=light"), "theme retained in folder links");
                var toggle = Regex.Match(nested, @"<header><a href='([^']+)'>Dark theme");
                Check(toggle.Success, "theme switch link exists");
                string target = WebUtility.HtmlDecode(toggle.Groups[1].Value);
                string switched = Encoding.UTF8.GetString(Request(new Uri(url).GetLeftPart(UriPartial.Authority) + target, "GET", out status, out type));
                Check(status == 200 && switched.Contains("<body class='dark'>") && switched.Contains("sample.txt"), "theme switch preserves folder");
                page = Encoding.UTF8.GetString(Request(url + "?q=notes", "GET", out status, out type));
                Check(page.Contains("notes.txt") && !page.Contains("sample.txt") && !page.Contains("script.txt"), "search filter");
                byte[] data = Request(url + "?p=" + Enc("notes.txt") + "&mode=download", "GET", out status, out type);
                Check(status == 200 && Encoding.UTF8.GetString(data) == "hello", "file download");
                data = Request(url + "?p=" + Enc("notes.txt") + "&mode=preview", "GET", out status, out type);
                Check(status == 200 && type.StartsWith("text/plain"), "safe text preview");
                data = Request(url + "?mode=zip", "GET", out status, out type);
                using (var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
                    Check(status == 200 && zip.GetEntry("notes.txt") != null && zip.GetEntry("sub/sample.txt") != null, "ZIP includes nested files");
                Request(url + "?p=" + Enc("../outside") + "&mode=download", "GET", out status, out type);
                Check(status == 404, "traversal rejected");
                Request(url + "?p=" + Enc(".. /outside") + "&mode=download", "GET", out status, out type);
                Check(status == 404, "Windows path normalization rejected");
                Request(new Uri(url).GetLeftPart(UriPartial.Authority) + "/wrong/", "GET", out status, out type);
                Check(status == 404, "invalid token rejected");
                Request(url, "POST", out status, out type);
                Check(status == 405, "write method rejected");
                Request(url + "?p=" + Enc("notes.txt") + "&mode=preview", "GET", out status, out type);
                Check(status == 200, "preview remains available");
                Request(url + "?p=" + Enc("unsafe<script>.txt") + "&mode=download", "GET", out status, out type);
                Check(status == 404, "invalid filename rejected");
                Request(url, "HEAD", out status, out type);
                Check(status == 200, "HEAD supported");
            }
            Console.WriteLine(count + " checks passed."); return 0;
        } catch (Exception ex) { Console.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }
}
