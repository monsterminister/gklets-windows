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

Equal("nearest: corner", "bottomRight", AnchorPoint.Nearest(new PixelRect(800, 700, 100, 50), full).Name);
Equal("nearest: middle", "center", AnchorPoint.Nearest(new PixelRect(450, 375, 100, 50), full).Name);
Equal("nearest: edge", "left", AnchorPoint.Nearest(new PixelRect(0, 375, 100, 50), full).Name);
foreach (var name in AnchorPoint.Names)
    foreach (var (scale, work) in new[] { (1.0, full), (1.25, new PixelRect(-1920, 30, 1920, 1040)), (2.0, new PixelRect(0, 0, 2940, 1750)) })
    {
        AnchorPoint.TryParse(name, out var a);
        Equal($"place and back: {name} at {scale:0%}", (17.0, 23.0), a.Offsets(a.Place(17, 23, 101, 51, scale, work), scale, work));
    }

// ── Changing the config as text ──
string Patch(string text, int index, params (string, string)[] values)
{
    var p = new ConfigPatcher(text);
    foreach (var (k, v) in values) if (!p.Set(index, k, v)) return "refused";
    return p.Text;
}
Equal("replace value", "{\"gklets\":[{\"x\": 5 /* keep */, \"y\":2}]}", Patch("{\"gklets\":[{\"x\": 1 /* keep */, \"y\":2}]}", 0, ("x", "5")));
Equal("only the right Gklet", "{\"gklets\":[{\"x\":1},{\"x\":5}]}", Patch("{\"gklets\":[{\"x\":1},{\"x\":1}]}", 1, ("x", "5")));
Equal("add key on its own line", "{ \"gklets\": [\n  {\n    \"x\": 1,  // a\n    \"y\": 2,\n    \"align\": \"left\"  // b\n  }\n]}",
    Patch("{ \"gklets\": [\n  {\n    \"x\": 1,  // a\n    \"y\": 2  // b\n  }\n]}", 0, ("align", "\"left\"")));
Equal("add key, trailing comma, CRLF", "{\"gklets\":[{\r\n  \"x\": 1,\r\n  \"y\": 2,\r\n}]}", Patch("{\"gklets\":[{\r\n  \"x\": 1,\r\n}]}", 0, ("y", "2")));
Equal("add key in one line", "{\"gklets\":[{ \"x\": 1, \"y\": 2 }]}", Patch("{\"gklets\":[{ \"x\": 1 }]}", 0, ("y", "2")));
Equal("add key to empty object", "{\"gklets\":[{ \"x\": 1 }]}", Patch("{\"gklets\":[{}]}", 0, ("x", "1")));
Equal("braces and quotes in strings and comments", "{/* { \" */\"a\":\"}\\\"{\",\"gklets\":[{\"c\":\"x: [}\", // ]}\n\"x\":7}]}",
    Patch("{/* { \" */\"a\":\"}\\\"{\",\"gklets\":[{\"c\":\"x: [}\", // ]}\n\"x\":1}]}", 0, ("x", "7")));
Equal("no such Gklet", "refused", Patch("{\"gklets\":[]}", 0, ("x", "1")));
Equal("key twice: the last one counts", "{\"gklets\":[{\"x\":1,\"x\":5}]}", Patch("{\"gklets\":[{\"x\":1,\"x\":2}]}", 0, ("x", "5")));
Equal("numbers", "-12.5 3", ConfigPatcher.Number(-12.5) + " " + ConfigPatcher.Number(3.0));
using (var reader = new StreamReader(typeof(AppConfig).Assembly.GetManifestResourceStream("config.json")!))
{
    var original = reader.ReadToEnd();
    var changed = Patch(original, 2, ("x", "99"), ("enabled", "false"), ("anchor", "\"left\""));
    var g = AppConfig.Parse(changed).Gklets;
    Equal("default config: changed", (99.0, false, "left"), (g[2].X, g[2].Enabled, g[2].Anchor));
    Equal("default config: others untouched", AppConfig.Key(AppConfig.Parse(original).Gklets[1]), AppConfig.Key(g[1]));
    Equal("default config: lines", original.Split('\n').Length + 1, changed.Split('\n').Length);
    Equal("default config: comments", original.Split("//").Length, changed.Split("//").Length);
}

// ── Keyboard shortcuts ──
Equal("shortcut", new HotKeySpec(11, 0x20, "Ctrl+Alt+Win+Space"), HotKeySpec.Parse("ctrl+alt+win+space"));
Equal("shortcut with Mac names", new HotKeySpec(11, 0x20, "Ctrl+Alt+Win+Space"), HotKeySpec.Parse("Ctrl + opt + cmd + Space"));
Equal("shortcut with function key", new HotKeySpec(4, 0x7B, "Shift+F12"), HotKeySpec.Parse("shift+f12"));
foreach (var bad in new[] { "space", "ctrl", "ctrl+a+b", "ctrl+f13", "ctrl+ä", "" }) Equal($"bad shortcut \"{bad}\"", null, HotKeySpec.Parse(bad));

Console.WriteLine(failed == 0 ? "All tests passed." : $"{failed} test(s) FAILED.");
return failed == 0 ? 0 : 1;
