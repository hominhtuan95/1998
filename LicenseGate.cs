using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows.Forms;

namespace MusicApp;

internal static class LicenseGate
{
    private static readonly string LicenseFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MusicLicense", "online-key.txt");
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };
    private static long deadline;
    private static string activeKey = "";

    public static bool Valid() => Stopwatch.GetTimestamp() < Interlocked.Read(ref deadline);

    private static Uri? Server()
    {
        var address = typeof(LicenseGate).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "MusicLicenseServer")?.Value;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)) ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return null;

        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/api/check");
    }

    private static async Task<string?> CheckAsync(string key, CancellationToken cancellationToken)
    {
        if (!Regex.IsMatch(key, @"\AMUSIC-[A-Za-z0-9_-]{32}\z"))
            return "Key online không đúng định dạng.";
        var endpoint = Server();
        if (endpoint is null)
            return "Bản này chưa được cấu hình địa chỉ máy chủ key.";

        try
        {
            using var registry = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var guid = registry?.GetValue("MachineGuid")?.ToString();
            if (string.IsNullOrWhiteSpace(guid))
                return "Không đọc được mã máy.";
            var machine = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(guid)));
            var started = Stopwatch.GetTimestamp();
            using var response = await Http.PostAsJsonAsync(endpoint, new { key, machine }, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                Interlocked.Exchange(ref deadline, 0);
                return "Key đã hết hạn, bị khóa, sai key hoặc đã kích hoạt trên máy khác.";
            }

            if (!response.IsSuccessStatusCode)
                return $"Máy chủ key trả về lỗi HTTP {(int)response.StatusCode}.";

            var result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("seconds", out var seconds) ||
                seconds.ValueKind != JsonValueKind.Number || !seconds.TryGetInt32(out var remaining) ||
                remaining is < 1 or > 120)
                return "Phản hồi từ máy chủ key không hợp lệ.";

            Interlocked.Exchange(ref deadline, started + Stopwatch.Frequency * remaining);
            return Valid() ? null : "Thời hạn xác thực đã hết. Hãy thử lại.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or JsonException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return "Không thể xác thực key. Hãy kiểm tra kết nối và thử lại.";
        }
    }

    public static bool Activate()
    {
        using var dialog = new Form
        {
            Text = "Kích hoạt Music online", ClientSize = new Size(520, 160),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false
        };
        var input = new TextBox { Left = 14, Top = 38, Width = 492 };
        var button = new Button { Text = "Kích hoạt", Left = 14, Top = 72, Width = 110 };
        var status = new Label { Left = 14, Top = 108, Width = 492, Height = 44 };
        using var closed = new CancellationTokenSource();
        dialog.FormClosed += (_, _) => closed.Cancel();
        dialog.Controls.AddRange(new Control[]
        {
            new Label { Text = "Nhập key online", Left = 14, Top = 14, AutoSize = true },
            input, button, status
        });
        dialog.AcceptButton = button;
        button.Click += async (_, _) =>
        {
            var key = input.Text.Trim();
            button.Enabled = input.Enabled = false;
            status.Text = "Đang xác thực…";
            try
            {
                var error = await CheckAsync(key, closed.Token);
                if (closed.IsCancellationRequested)
                    return;
                if (error is not null)
                {
                    status.Text = error;
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(LicenseFile)!);
                File.WriteAllText(LicenseFile, key);
                activeKey = key;
                dialog.DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException) when (closed.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                status.Text = "Không lưu được key trên máy.";
            }
            finally
            {
                if (!dialog.IsDisposed && !closed.IsCancellationRequested)
                    button.Enabled = input.Enabled = true;
            }
        };
        dialog.Shown += (_, _) =>
        {
            try
            {
                input.Text = File.ReadAllText(LicenseFile).Trim();
                if (input.Text.Length > 0)
                    button.PerformClick();
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                status.Text = "Không đọc được key đã lưu.";
            }
        };
        return dialog.ShowDialog() == DialogResult.OK;
    }

    public static async Task MonitorAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
                await CheckAsync(activeKey, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }
}
