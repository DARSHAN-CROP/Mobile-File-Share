using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MobileShare {
    // A different stable capability for each folder, protected for the current Windows user.
    public static class PermanentLink {
        public static string ForFolder(string folder, string keyFile = null) {
            string file = keyFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MobileFileShare", "link-key.dat");
            string dir = Path.GetDirectoryName(file);
            Directory.CreateDirectory(dir);
            byte[] key;
            using (var stream = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
                if (stream.Length == 0) {
                    key = new byte[32];
                    using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(key);
                    byte[] protectedKey = ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser);
                    stream.Write(protectedKey, 0, protectedKey.Length); stream.Flush();
                } else {
                    if (stream.Length > 4096) throw new IOException("Saved link key is invalid.");
                    byte[] blob = new byte[(int)stream.Length];
                    int offset = 0, read;
                    while (offset < blob.Length && (read = stream.Read(blob, offset, blob.Length - offset)) > 0) offset += read;
                    if (offset != blob.Length) throw new IOException("Saved link key could not be read.");
                    key = ProtectedData.Unprotect(blob, null, DataProtectionScope.CurrentUser);
                    if (key.Length != 32) throw new IOException("Saved link key is invalid.");
                }
            }
            string canonical = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
            try {
                using (var hmac = new HMACSHA256(key))
                    return BitConverter.ToString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "").ToLowerInvariant();
            } finally { Array.Clear(key, 0, key.Length); }
        }
    }
    public sealed class ShareServer : IDisposable {
        readonly string root;
        readonly string token;
        readonly TcpListener listener;
        readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
        readonly object gate = new object();
        volatile bool running;
        public string Url { get; private set; }
        public ShareServer(string folder, IPAddress address, int port, string permanentToken = null) {
            root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
            if (root.Length <= 2 || !Directory.Exists(root)) throw new IOException("Choose a folder inside a drive, not the drive root.");
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked folders cannot be shared.");
            byte[] random = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
            token = BitConverter.ToString(random).Replace("-", "").ToLowerInvariant();
            if (permanentToken != null) {
                if (permanentToken.Length != 64 || System.Text.RegularExpressions.Regex.IsMatch(permanentToken, "[^0-9a-f]"))
                    throw new ArgumentException("Invalid private link key.");
                token = permanentToken;
            }
            listener = new TcpListener(address, port);
            listener.Server.ExclusiveAddressUse = true;
            listener.Start(16);
            Url = "http://" + address + ":" + ((IPEndPoint)listener.LocalEndpoint).Port + "/" + token + "/";
            running = true;
            var thread = new Thread(AcceptLoop); thread.IsBackground = true; thread.Start();
        }
        void AcceptLoop() {
            while (running) {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); } catch { break; }
                lock (gate) {
                    if (!running || clients.Count >= 8) { client.Close(); continue; }
                    clients.Add(client);
                }
                ThreadPool.QueueUserWorkItem(delegate {
                    try { using (client) { client.ReceiveTimeout = 5000; client.SendTimeout = 30000; Handle(client.GetStream()); } }
                    catch (Exception) { }
                    finally { lock (gate) clients.Remove(client); }
                });
            }
        }
        static string Escape(string value) {
            return System.Security.SecurityElement.Escape(value) ?? "";
        }
        static string Encode(string value) {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+','-').Replace('/','_');
        }
        static string Decode(string value) {
            if (value.Length > 4096) throw new IOException();
            string s = value.Replace('-','+').Replace('_','/');
            s = s.PadRight((s.Length + 3) / 4 * 4, '=');
            return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(s));
        }
        string Link(string relative, string mode, bool dark = true) {
            return "/" + token + "/" + (relative.Length == 0 ? "?" : "?p=" + Encode(relative) + "&amp;") +
                "mode=" + mode + (dark ? "&amp;theme=dark" : "&amp;theme=light");
        }
        // Check every component before opening. Never follow junctions or symbolic links.
        string SafePath(string relative) {
            string current = root;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException();
            if (relative.Length == 0) return current;
            if (relative.IndexOf('\\') >= 0 || relative.IndexOf(':') >= 0 || relative.StartsWith("/")) throw new IOException();
            foreach (string part in relative.Split('/')) {
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException();
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException();
            }
            return current;
        }
        static void Headers(Stream stream, int status, string type, long length, string disposition, bool head) {
            string reason = status == 200 ? "OK" : status == 405 ? "Method Not Allowed" : "Not Found";
            string h = "HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: " + type +
                "\r\nContent-Length: " + length + "\r\nConnection: close\r\nCache-Control: no-store" +
                "\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer" +
                "\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; sandbox allow-downloads allow-forms" +
                (disposition == null ? "" : "\r\nContent-Disposition: " + disposition) + "\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(h); stream.Write(bytes, 0, bytes.Length);
        }
        static void Reply(Stream stream, int status, string text, bool head) {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Headers(stream, status, "text/html; charset=utf-8", bytes.Length, null, head);
            if (!head) stream.Write(bytes, 0, bytes.Length);
        }
        static void Copy(Stream input, Stream output) {
            byte[] buffer = new byte[65536]; int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, n);
        }
        void Handle(Stream stream) {
            var request = new StringBuilder(); int b;
            while (request.Length < 16384 && (b = stream.ReadByte()) != -1) {
                request.Append((char)b);
                int n = request.Length;
                if (n >= 4 && request[n-4] == '\r' && request[n-3] == '\n' && request[n-2] == '\r' && request[n-1] == '\n') break;
            }
            string[] first = request.ToString().Split(new string[] {"\r\n"}, StringSplitOptions.None)[0].Split(' ');
            if (first.Length != 3 || request.Length >= 16384) { Reply(stream, 404, "Invalid request", false); return; }
            bool head = first[0] == "HEAD";
            if (!head && first[0] != "GET") { Reply(stream, 405, "Read-only access", false); return; }
            string prefix = "/" + token + "/";
            if (!first[1].StartsWith(prefix, StringComparison.Ordinal)) { Reply(stream, 404, "Use the full private link.", head); return; }
            try {
                string tail = first[1].Substring(prefix.Length);
                if (tail.Length != 0 && !tail.StartsWith("?")) throw new IOException();
                var query = System.Web.HttpUtility.ParseQueryString(tail.Length == 0 ? "" : tail.Substring(1));
                string relative = String.IsNullOrEmpty(query["p"]) ? "" : Decode(query["p"]);
                string path = SafePath(relative);
                string mode = query["mode"] ?? "";
                if (Directory.Exists(path)) {
                    if (mode == "zip") { SendZip(stream, path, head); return; }
                    Reply(stream, 200, Page(path, relative, query["q"] ?? "", query["theme"] != "light"), head); return;
                }
                if (!File.Exists(path) || (mode != "download" && mode != "preview")) throw new IOException();
                string previewType = null;
                if (mode == "preview") {
                    switch (Path.GetExtension(path).ToLowerInvariant()) {
                        case ".jpg": case ".jpeg": previewType = "image/jpeg"; break;
                        case ".png": previewType = "image/png"; break;
                        case ".gif": previewType = "image/gif"; break;
                        case ".webp": previewType = "image/webp"; break;
                        case ".txt": case ".csv": case ".json": case ".md": case ".log": previewType = "text/plain; charset=utf-8"; break;
                        default: throw new IOException();
                    }
                }
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                    Headers(stream, 200, previewType ?? "application/octet-stream", file.Length, previewType != null ? "inline" : "attachment; filename*=UTF-8''" + Uri.EscapeDataString(Path.GetFileName(path)), head);
                    if (!head) Copy(file, stream);
                }
            } catch (IOException) { Reply(stream, 404, "File or folder unavailable.", head); }
              catch (UnauthorizedAccessException) { Reply(stream, 404, "File or folder unavailable.", head); }
              catch (FormatException) { Reply(stream, 404, "Invalid link.", head); }
              catch (ArgumentException) { Reply(stream, 404, "Invalid link.", head); }
        }
        IEnumerable<string> Entries(string directory) {
            foreach (string entry in Directory.GetFileSystemEntries(directory)) {
                FileAttributes attr;
                try { attr = File.GetAttributes(entry); } catch (IOException) { continue; }
                if ((attr & FileAttributes.ReparsePoint) == 0) yield return entry;
            }
        }
        static bool CanPreview(string name) {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" || ext == ".webp" ||
                ext == ".txt" || ext == ".csv" || ext == ".json" || ext == ".md" || ext == ".log";
        }
        string Page(string path, string relative, string search, bool dark) {
            var s = new StringBuilder();
            s.Append("<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Mobile File Share</title><style>");
            s.Append(":root{color-scheme:dark;--bg:#12151b;--surface:#20252e;--hero:#1a3049;--text:#e7edf6;--muted:#aab8ca;--link:#8ac7ff;--line:#394353;--input:#171b23;--accent:#a9d8ff;--ink:#10243a}");
            s.Append("body.light{color-scheme:light;--bg:#f0f4f8;--surface:#fff;--hero:#183b60;--text:#182a40;--muted:#52677f;--link:#155a96;--line:#dce5ed;--input:#fff;--accent:#c6ebff;--ink:#153a5b}");
            s.Append("*{box-sizing:border-box}body{font:16px system-ui,sans-serif;background:var(--bg);color:var(--text);margin:0}main{max-width:820px;margin:24px auto;padding:12px}.hero{background:var(--hero);color:#fff;padding:24px;border-radius:18px}h1{overflow-wrap:anywhere;margin:8px 0}a{color:var(--link);text-decoration:none;font-weight:600}.button{display:inline-block;background:var(--accent);color:var(--ink);padding:10px 14px;border-radius:9px}.panel{background:var(--surface);border-radius:14px;margin-top:16px;overflow:hidden}.row{display:flex;align-items:center;gap:12px;border-bottom:1px solid var(--line);padding:16px}.name{flex:1;overflow-wrap:anywhere;min-width:0}small{display:block;color:var(--muted)}nav,footer{padding:12px;color:var(--muted)}input,button{font:inherit;border:1px solid var(--line);border-radius:8px;background:var(--input);color:var(--text);padding:9px}button{cursor:pointer}header{display:flex;justify-content:flex-end;margin-bottom:12px}header a{border:1px solid var(--line);background:var(--surface);padding:8px 12px;border-radius:9px}:focus-visible{outline:2px solid var(--link);outline-offset:2px}@media(max-width:480px){main{margin:8px auto}.row{gap:8px;padding:12px 8px;font-size:14px}input{max-width:100%}}</style></head><body class='");
            s.Append(dark ? "dark" : "light").Append("'><main><header><a href='").Append(Link(relative,"list",!dark))
                .Append("'>").Append(dark ? "Light theme" : "Dark theme").Append("</a></header>");
            s.Append("<section class='hero'><small style='color:#b5dfff'>PRIVATE FILE SHARE</small><h1>").Append(Escape(Path.GetFileName(path))).Append("</h1><p>Read-only folder access</p><a class='button' href='").Append(Link(relative,"zip",dark)).Append("'>Download folder ZIP</a></section>");
            s.Append("<section class='panel'><nav><a href='").Append(Link("","list",dark)).Append("'>Shared folder</a>");
            if (relative.Length > 0) {
                string accum = "";
                foreach (string part in relative.Split('/')) {
                    accum = accum.Length == 0 ? part : accum + "/" + part;
                    s.Append(" / <a href='").Append(Link(accum,"list",dark)).Append("'>").Append(Escape(part)).Append("</a>");
                }
            }
            s.Append("</nav><form method='get' style='padding:12px'><input type='hidden' name='theme' value='").Append(dark ? "dark" : "light")
                .Append("'><input type='hidden' name='p' value='").Append(Encode(relative))
                .Append("'><input name='q' placeholder='Search this folder' value='").Append(Escape(search))
                .Append("'><button type='submit'>Search</button> <a href='").Append(Link(relative,"list",dark)).Append("'>Clear</a></form>");
            foreach (string entry in Entries(path)) {
                string name = Path.GetFileName(entry);
                if (name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string rel = relative.Length == 0 ? name : relative + "/" + name;
                bool dir = Directory.Exists(entry);
                s.Append("<div class='row'><span>").Append(dir ? "📁" : "📄").Append("</span><div class='name'>");
                if (dir) s.Append("<a href='").Append(Link(rel,"list",dark)).Append("'>").Append(Escape(name)).Append("</a>");
                else s.Append(Escape(name)).Append("<small>").Append(new FileInfo(entry).Length.ToString("N0")).Append(" bytes</small>");
                s.Append("</div>");
                if (!dir && CanPreview(name)) s.Append("<a href='").Append(Link(rel,"preview",dark)).Append("'>Preview</a>");
                s.Append("<a href='").Append(Link(rel,dir ? "zip" : "download",dark)).Append("'>").Append(dir ? "ZIP" : "Download").Append("</a></div>");
            }
            s.Append("</section><footer>Keep this private link trusted.</footer></main></body></html>");
            return s.ToString();
        }
        void SendZip(Stream stream, string directory, bool head) {
            string temp = Path.GetTempFileName();
            try {
                using (var file = new FileStream(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose)) {
                    using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true)) {
                        var pending = new Stack<string>(); pending.Push(directory);
                        while (pending.Count > 0 && running) {
                            string current = pending.Pop();
                            foreach (string entry in Entries(current)) {
                                if (Directory.Exists(entry)) pending.Push(entry);
                                else {
                                    string rel = entry.Substring(directory.Length + 1).Replace('\\','/');
                                    var item = zip.CreateEntry(rel, CompressionLevel.Fastest);
                                    using (var input = File.OpenRead(entry))
                                    using (var output = item.Open()) Copy(input, output);
                                }
                            }
                        }
                    }
                    file.Position = 0;
                    Headers(stream, 200, "application/zip", file.Length, "attachment; filename=shared-folder.zip", head);
                    if (!head) Copy(file, stream);
                }
            } finally { try { File.Delete(temp); } catch (IOException) {} }
        }
        public void Dispose() {
            running = false; listener.Stop();
            lock (gate) { foreach (var client in clients) client.Close(); }
        }
    }
}
