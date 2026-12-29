using System;
using System.Net;
using System.Net.Http;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;

namespace HKMP.List.Client.Skins;

internal static class DriveArchiveClient
{
    internal const string Id = "1dQDtsAniA12knZOt2vaiSQZopbN9mw3s";
    internal const long MaxBytes = 2L << 30;

    internal static Uri Confirm(string html)
    {
        const string target = "https://drive.usercontent.google.com/download";
        if (!html.Contains("action=\"" + target + "\"")) throw new IOException("Google Drive · quota or login required");
        var query = new StringBuilder("?id=" + Id + "&export=download");
        bool valid = false;
        foreach (Match m in Regex.Matches(html, "name=\"(id|confirm|uuid|at)\" value=\"([^\"]+)\""))
        {
            var name = m.Groups[1].Value;
            string value = WebUtility.HtmlDecode(m.Groups[2].Value);
            if (name == "id") { valid = value == Id; continue; }
            query.Append("&" + name + "=" + Uri.EscapeDataString(value));
        }
        if (!valid) throw new IOException("Google Drive · unexpected file");
        return new Uri(target + query);
    }

    internal static async Task<string> Download(string file, Action<string> report, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true });
                var url = new Uri("https://drive.google.com/uc?export=download&id=" + Id);
                bool confirmed = false;
                for (int i = 0; i < 6; i++)
                {
                    if (url.Scheme != "https" || !url.IsDefaultPort || !(url.Host == "drive.google.com" ||
                        url.Host == "drive.usercontent.google.com" || url.Host.EndsWith(".googleusercontent.com", StringComparison.Ordinal)))
                        throw new IOException("Unexpected Drive redirect");
                    using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                    {
                        url = new Uri(url, response.Headers.Location ?? throw new IOException("Invalid redirect"));
                        continue;
                    }
                    if ((int)response.StatusCode >= 500) throw new HttpRequestException("Google Drive unavailable");
                    if (response.StatusCode != HttpStatusCode.OK) throw new IOException("Google Drive · HTTP " + (int)response.StatusCode);
                    bool html = response.Content.Headers.ContentType?.MediaType == "text/html";
                    if (html && confirmed) throw new IOException("Drive quota or login required");
                    long limit = html ? 262144 : MaxBytes;
                    long expected = response.Content.Headers.ContentLength ?? 0;
                    long total = expected;
                    if (total <= 0 && !html && response.Headers.TryGetValues("X-Goog-Stored-Content-Length",out var lengths))
                    {
                        foreach (string length in lengths)
                            if (long.TryParse(length,out total) && total > 0) break;
                    }
                    if (total > limit) throw new InvalidDataException("Drive response too large");
                    using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using Stream output = html ? new MemoryStream() : new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
                    using var hash = SHA256.Create();
                    long received = 0, stamp = -100;
                    var watch = Stopwatch.StartNew();
                    var buffer = new byte[131072];
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    using var abort = timeout.Token.Register(stream.Dispose);
                    for (;;)
                    {
                        timeout.CancelAfter(45000);
                        int read = await stream.ReadAsync(buffer,0,buffer.Length,timeout.Token).ConfigureAwait(false);
                        timeout.CancelAfter(-1);
                        token.ThrowIfCancellationRequested();
                        if (read == 0) break;
                        received += read;
                        if (received > limit) throw new InvalidDataException("Size limit reached");
                        output.Write(buffer,0,read);
                        hash.TransformBlock(buffer,0,read,buffer,0);
                        if (!html && watch.ElapsedMilliseconds - stamp >= 100)
                        {
                            stamp = watch.ElapsedMilliseconds;
                            report((total > 0 ? $"{Math.Min(100,received * 100d / total):F1}%   ·   " : "") +
                                   $"{received / 1048576d:F1}" + (total > 0 ? $" / {total / 1048576d:F1}" : "") + " MiB   ·   " +
                                   $"{received / 1048576d / Math.Max(.1,watch.Elapsed.TotalSeconds):F1} MiB/s");
                        }
                    }
                    if (expected > 0 && received != expected) throw new HttpRequestException("Incomplete download");
                    if (html)
                    {
                        url = Confirm(Encoding.UTF8.GetString(((MemoryStream)output).ToArray()));
                        confirmed = true;
                        continue;
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    return BitConverter.ToString(hash.Hash).Replace("-", "");
                }
                throw new IOException("Too many Google Drive redirects");
            }
            catch (HttpRequestException) when (attempt < 2 && !token.IsCancellationRequested)
            {
                await Task.Delay(1000 * (attempt + 1), token);
            }
        }
    }
}
