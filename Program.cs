using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using MaxiCodeDecoder;
using MaxiCodeDecoder.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

Console.OutputEncoding = Encoding.UTF8;
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

var jsonOpts = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    IncludeFields = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

if (args.Contains("--selftest"))
{
    string? dir = args.SkipWhile(a => a != "--selftest").Skip(1).FirstOrDefault(a => !a.StartsWith("--"));
    ExitNow(SelfTest.Run(dir));
}

if (args.Contains("--make-sample"))
{
    string outPath = args.SkipWhile(a => a != "--make-sample").Skip(1).FirstOrDefault() ?? "sample.png";
    var cw = TestEncoder.EncodeScm(2, "152382802", 840, 1, SelfTest.UpsSecondary);
    var img = TestEncoder.Render(cw, 330, 320, TestEncoder.Transform(165, 160, 9.5, -7, false, 0.0006, -0.0004, 0.02), 0.7, 5, 7, 0.03);
    File.WriteAllBytes(outPath, img.ToPng());
    Console.WriteLine("sample written: " + outPath);
    return 0;
}

var files = args.Where(a => !a.StartsWith("--") && File.Exists(a)).ToList();
if (args.Contains("--trace")) BullseyeFinder.Trace = s => Console.WriteLine("  trace: " + s);
if (files.Count > 0)
{
    bool asJson = args.Contains("--json");
    int rc = 0;
    foreach (var f in files)
    {
        var result = ImageService.DecodeFile(File.ReadAllBytes(f), out int frame, out string? loadError);
        if (asJson) Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions(jsonOpts) { WriteIndented = true }));
        else ConsoleReport.Print(f, result, loadError, args.Contains("--full"));
        if (result != null && args.Contains("--overlay"))
        {
            string outPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(f))!, Path.GetFileNameWithoutExtension(f) + ".overlay.png");
            OverlayWriter.Write(GrayImage.Load(File.ReadAllBytes(f))[frame], result, outPath);
            Console.WriteLine("  overlay written: " + outPath);
        }
        if (result == null || !result.Symbols.Any(s => s.Success)) rc = 1;
    }
    ExitNow(rc);
}

int port = 5077;
var pi = Array.IndexOf(args, "--port");
if (pi >= 0 && pi + 1 < args.Length) int.TryParse(args[pi + 1], out port);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = Array.Empty<string>(),
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot"),
});
builder.Logging.ClearProviders();
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 200 * 1024 * 1024);
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/decode", async (HttpRequest req) =>
{
    if (!req.HasFormContentType) return Results.BadRequest(new { error = "multipart form expected" });
    var form = await req.ReadFormAsync();
    var file = form.Files.GetFile("image");
    if (file == null) return Results.BadRequest(new { error = "no image" });
    using var ms = new MemoryStream();
    await file.CopyToAsync(ms);
    bool wantPreview = form["preview"] == "1";
    var bytes = ms.ToArray();
    var payload = await Task.Run(() =>
    {
        var r = ImageService.DecodeFile(bytes, out int frame, out string? err, wantPreview, out string? preview);
        return new { fileName = file.FileName, error = err, result = r, frame, preview };
    });
    return Results.Json(payload, jsonOpts);
});

app.MapPost("/api/encode", async (HttpRequest req) =>
{
    var r = await JsonSerializer.DeserializeAsync<MaxiCodeDecoder.Ups.UpsEncodeRequest>(req.Body, jsonOpts) ?? new();
    var result = await Task.Run(() => EncodeService.Run(r));
    return Results.Json(result, jsonOpts);
});

app.MapGet("/api/lookups", () => Results.Json(new { countries = MaxiCodeDecoder.Ups.Countries.All, services = MaxiCodeDecoder.Ups.Services.All }, jsonOpts));

app.MapPost("/api/text", async (HttpRequest req) =>
{
    using var sr = new StreamReader(req.Body, Encoding.UTF8);
    var body = await sr.ReadToEndAsync();
    var doc = JsonDocument.Parse(body);
    string text = doc.RootElement.GetProperty("text").GetString() ?? "";
    return Results.Json(TextAnalyzer.Analyze(text), jsonOpts);
});

string url = $"http://127.0.0.1:{port}/";
app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine();
    Console.WriteLine("  ███ UPS MaxiCode Decoder ███");
    Console.ResetColor();
    Console.WriteLine($"  Running at {url}");
    Console.WriteLine("  Close this window (or press Ctrl+C) to stop.");
    Console.WriteLine();
    if (!args.Contains("--no-browser"))
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
});
app.Run();
ExitNow(0);
return 0;

// Terminates immediately: avoids rare shutdown hangs of WinRT/WPF interop that could keep port 5077 blocked.
static void ExitNow(int code)
{
    Console.Out.Flush();
    Console.Error.Flush();
    MaxiCodeDecoder.NativeExit.Terminate(code);
}

namespace MaxiCodeDecoder
{
    public static class ImageService
    {
        public static ReadResult? DecodeFile(byte[] data, out int frameIndex, out string? error)
            => DecodeFile(data, out frameIndex, out error, false, out _);

        public static ReadResult? DecodeFile(byte[] data, out int frameIndex, out string? error, bool wantPreview, out string? previewPng)
        {
            frameIndex = 0; error = null; previewPng = null;
            List<GrayImage> frames;
            try { frames = GrayImage.Load(data); }
            catch (Exception ex)
            {
                error = "Could not read the image (" + ex.Message.Trim() + "). Supported: PNG, JPG, BMP, GIF, TIFF, WebP (with Windows codec), ICO.";
                return null;
            }
            ReadResult? first = null;
            for (int i = 0; i < frames.Count; i++)
            {
                var r = MaxiCodeReader.Read(frames[i]);
                first ??= r;
                if (r.Symbols.Any(s => s.Success) || i == frames.Count - 1)
                {
                    frameIndex = i;
                    if (wantPreview) previewPng = "data:image/png;base64," + Convert.ToBase64String(frames[i].ToPng());
                    return r.Symbols.Any(s => s.Success) ? r : first;
                }
            }
            return first;
        }
    }
}
