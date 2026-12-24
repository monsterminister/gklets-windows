using Gklets;

var failed = 0;
void Equal<T>(string what, T expected, T actual)
{
    var ok = EqualityComparer<T>.Default.Equals(expected, actual);
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "ok    " : "FAILED")} {what}{(ok ? "" : $": expected {expected}, got {actual}")}");
}
string Error(string json)
{
    try { AppConfig.Parse(json); return "no error"; } catch (ConfigException e) { return e.Message; }
}
const string Box = "\"x\": 1, \"y\": 2, \"width\": 3, \"height\": 4";

// ── Config ──
using (var reader = new StreamReader(typeof(AppConfig).Assembly.GetManifestResourceStream("config.json")!))
{
    var c = AppConfig.Parse(reader.ReadToEnd());
    Equal("default config: Gklets", 4, c.Gklets.Count);
    Equal("default config: line styles", 96.0, c.Gklets[0].LineStyles![0].FontSize);
}
var small = AppConfig.Parse($"// hi\n{{ \"gklets\": [ {{ {Box}, /* c */ \"later\": true, }}, ] }}").Gklets[0];
Equal("comments, trailing commas, unknown fields", 3.0, small.Width);
Equal("default interval", 10.0, small.Interval);
Equal("default enabled", true, small.Enabled);
Equal("same settings, same key", AppConfig.Key(small), AppConfig.Key(small with { }));
Equal("other settings, other key", false, AppConfig.Key(small) == AppConfig.Key(small with { LineStyles = [new LineStyle { FontSize = 9 }] }));
Equal("missing gklets", true, Error("{}").Contains("gklets"));
Equal("gklets null", true, Error("{ \"gklets\": null }").Contains("gklets"));
Equal("missing width", true, Error("{ \"gklets\": [ { \"x\": 1, \"y\": 2, \"height\": 4 } ] }").Contains("width"));
Equal("wrong type names line", true, Error($"{{ \"gklets\": [\n{{ \"interval\": \"5\", {Box} }} ] }}").StartsWith("Line 2 "));
Equal("broken JSON names line", true, Error("{\n \"gklets\": [\n oops ] }").StartsWith("Line 3"));
Equal("empty file", true, Error("").StartsWith("Line 1"));
Equal("unknown anchor", true, Error($"{{ \"gklets\": [ {{ \"name\": \"a\", \"anchor\": \"middle\", {Box} }} ] }}").StartsWith("a: unknown anchor"));
Equal("negative size", true, Error("{ \"gklets\": [ { \"x\": 1, \"y\": 2, \"width\": -3, \"height\": 4 } ] }").Contains("width"));
Equal("line style null", "no error", Error($"{{ \"gklets\": [ {{ \"lineStyles\": [ null ], {Box} }} ] }}"));

// ── Colors ──
Equal("color", ((byte)0x12, (byte)0x34, (byte)0x56, (byte)255), ColorCode.Parse("#123456", default));
Equal("color with opacity", ((byte)255, (byte)255, (byte)255, (byte)0xCC), ColorCode.Parse("#FFFFFFCC", default));
Equal("bad color", ((byte)1, (byte)2, (byte)3, (byte)4), ColorCode.Parse("red", (1, 2, 3, 4)));

// ── Anchors ──
PixelRect At(string name, double x, double y, double scale, PixelRect work)
{
    AnchorPoint.TryParse(name, out var a);
    return a.Place(x, y, 100, 50, scale, work);
}
var full = new PixelRect(0, 0, 1000, 800);
Equal("topLeft", new PixelRect(10, 20, 100, 50), At("topLeft", 10, 20, 1, full));
Equal("top", new PixelRect(460, 20, 100, 50), At("top", 10, 20, 1, full));
Equal("topRight", new PixelRect(890, 20, 100, 50), At("topRight", 10, 20, 1, full));
Equal("left", new PixelRect(10, 395, 100, 50), At("left", 10, 20, 1, full));
Equal("center", new PixelRect(460, 395, 100, 50), At("center", 10, 20, 1, full));
Equal("right", new PixelRect(890, 395, 100, 50), At("right", 10, 20, 1, full));
Equal("bottomLeft", new PixelRect(10, 730, 100, 50), At("bottomLeft", 10, 20, 1, full));
Equal("bottom", new PixelRect(460, 730, 100, 50), At("bottom", 10, 20, 1, full));
Equal("bottomRight", new PixelRect(890, 730, 100, 50), At("bottomRight", 10, 20, 1, full));
Equal("200 %", new PixelRect(780, 660, 200, 100), At("bottomRight", 10, 20, 2, full));
Equal("150 % on a display left of the main one", new PixelRect(-1905, 130, 150, 75), At("topLeft", 10, 20, 1.5, new PixelRect(-1920, 100, 1920, 1080)));
Equal("kept on screen", new PixelRect(900, 0, 100, 50), At("topLeft", 5000, -30, 1, full));
Equal("never larger than the screen", new PixelRect(0, 0, 60, 40), At("center", 0, 0, 1, new PixelRect(0, 0, 60, 40)));
Equal("no anchor = topLeft", true, AnchorPoint.TryParse(null, out var none) && none == new AnchorPoint(0, 0));

Console.WriteLine(failed == 0 ? "All tests passed." : $"{failed} test(s) FAILED.");
return failed == 0 ? 0 : 1;
