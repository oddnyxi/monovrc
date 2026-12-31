using System; using System.IO; using System.Net; using System.Reflection; using HarmonyLib; using MelonLoader; using MelonLoader.TinyJSON; using UnityEngine; using UnityEngine.UI;
[assembly: MelonInfo(typeof(TestMod), "Test", "1.0", "x")] [assembly: MelonGame("VRChat", "VRChat")]
public class TestMod : MelonMod {
  static void T(string n, bool ok) { MelonLogger.Msg((ok ? "PASS " : "FAIL ") + n); }
  static void Web(string n, string u, bool good) { bool got = false; string bad = ""; try { using (var w = new WebClient()) got = w.DownloadString(u) == "ok"; } catch (WebException e) { bad = e.Status + ""; } T(n + " " + bad, got == good); }
  int frames, gui, lates; bool late, scene; MelonPreferences_Entry<string> s; MelonPreferences_Entry<float> f; MelonPreferences_Entry<bool> b; MelonPreferences_Entry<int> i;
  static string logged, seen; static int tagged; static object inst; static Text label;
  static bool PreWarn(ref Il2CppSystem.Object message) { logged = message.ToString(); return logged != "stop me"; }
  static void PostText(Text __instance, ref string __result) { inst = __instance; __result = __result + "!"; }
  static bool PreSet(Text __instance, ref string value) { seen = value; value = "changed"; return true; }
  static void Throws() { throw new Exception("on purpose"); }
  static void PreAwake(MonoBehaviour __instance) { tagged++; }
  public override void OnApplicationStart() {
    var c = MelonPreferences.CreateCategory("Nebula"); s = c.CreateEntry("Word", "def"); f = c.CreateEntry("Size", 1f); b = c.CreateEntry("On", true); i = c.CreateEntry("Count", 3);
    T("settings from MelonLoader taken over", s.Value == "a \"b\" \\ c" && f.Value == 2.5f && !b.Value && i.Value == 7);
    var j = JSON.Load("{\"a\":[1,2,{\"b\":\"x\\u00e9\"}]}"); T("json", (string)j["a"][2]["b"] == "x\u00e9");
    var h = new HarmonyLib.Harmony("t"); const BindingFlags all = BindingFlags.NonPublic | BindingFlags.Static; Func<string, HarmonyMethod> M = n => new HarmonyMethod(typeof(TestMod).GetMethod(n, all));
    h.Patch(typeof(Text).GetMethod("get_text"), null, M("PostText")); h.Patch(typeof(Text).GetMethod("set_text"), M("PreSet"));
    var go = new GameObject("c"); go.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay; var l = new GameObject("l"); l.transform.SetParent(go.transform, false); label = l.AddComponent<Text>();
    try { label.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (Exception e) { MelonLogger.Msg("no font here: " + e.Message); } label.fontSize = 30; label.color = Color.red; label.rectTransform.sizeDelta = new Vector2(600, 200);
    label.text = "hello"; T("prefix sees and changes a string", seen == "hello"); T("postfix changes the result", label.text == "changed!"); T("postfix gets the instance", (inst as Text) != null && ((Text)inst).Pointer == label.Pointer);
    h.Unpatch(typeof(Text).GetMethod("get_text"), HarmonyPatchType.All, "t"); T("patch taken out again", label.text == "changed");
    h.Patch(typeof(Text).GetMethod("get_text"), M("Throws")); string got = null; try { got = label.text; } catch (Exception e) { got = "threw " + e.GetType(); } MelonLogger.Msg("after a patch that throws: " + got); h.UnpatchSelf();
    label.text = "Nebula without MelonLoader"; T("all patches out", label.text == "Nebula without MelonLoader");
    int hits = 0; var bt = l.AddComponent<Button>(); bt.onClick.AddListener((Action)(() => hits++)); bt.onClick.Invoke(); T("the game calls our code back", hits == 1);
    bool ml = false; foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name.Contains("Melon")) ml = true; T("no MelonLoader in memory", !ml);
    System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { using (var w = new WebClient()) T("web", w.DownloadString("http://127.0.0.1:8099/x") == "ok"); } catch (Exception e) { MelonLogger.Msg("FAIL web " + e.Message); }
Web("a good certificate is accepted", "https://localhost:8443/x", true); Web("one for another address isn't", "https://127.0.0.1:8443/x", false); Web("one nobody vouches for isn't", "https://localhost:8444/x", false);
      try { using (var c = new System.Net.Http.HttpClient()) T("the way the bots ask", c.GetStringAsync("https://localhost:8443/x").Result == "ok"); } catch (Exception e) { MelonLogger.Msg("FAIL httpclient " + e); }
      foreach (var u in new[] { "wss://localhost:8443/ws", "wss://localhost:8444/ws" }) try { using (var w = new System.Net.WebSockets.ClientWebSocket()) { w.ConnectAsync(new Uri(u), default(System.Threading.CancellationToken)).Wait(); MelonLogger.Msg("ws " + w.State); } } catch (Exception e) { var x = e; while (x.InnerException != null) x = x.InnerException; T("web socket " + u, u.Contains("8443") == !(x.Message.Contains("ert") || x.Message.Contains("uthent") || x.Message.ToLower().Contains("trust"))); MelonLogger.Msg("   " + x.Message); } });
  }
  public override void OnApplicationLateStart() { late = true; T("late start on frame 0", frames == 0); }
  public override void OnSceneWasLoaded(int n, string name) { scene = true; MelonLogger.Msg("scene " + n + " " + name); }
  public override void OnUpdate() { frames++; if (frames == 200) { T("frames, late frames, overlay", lates > 190 && gui > 190); T("new scene noticed", scene); T("late start", late); s.Value = "z\"q"; f.Value = 3; } if (frames == 400) throw new Exception("said once");  if (frames > 420) Application.Quit(); }
  public override void OnLateUpdate() { lates++; } public override void OnGUI() { gui++; }
  public override void OnApplicationQuit() { T("quit", true); }
}
