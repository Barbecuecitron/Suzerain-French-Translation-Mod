// Suzerain Traduction FR - version compatible avec le jeu IL2CPP / base de données "Veins".
// Le jeu fait passer tous ses textes par StringExtensions.Localize(texte, id, chemin) :
// on remplace le résultat par la version française trouvée dans Translations.json.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using Newtonsoft.Json;

[assembly: MelonInfo(typeof(SuzerainTrad.TradMod), "Suzerain Traduction FR", "9.0.0", "Saint Pierre")]
[assembly: MelonGame("Torpor Games", "Suzerain")]

namespace SuzerainTrad
{
    public class TradMod : MelonMod
    {
        public override void OnInitializeMelon()
        {
            Translator.StartLoading(Path.Combine(Path.GetDirectoryName(MelonAssembly.Location), "SuzerainTrad", "Languages", "French"));

            var s = typeof(string);
            Patch(typeof(StringExtensions), nameof(StringExtensions.Localize), new[] { s, s, s }, nameof(LocalizeWithPath));
            Patch(typeof(StringExtensions), nameof(StringExtensions.LocalizeDynamicField), new[] { s, s, s }, nameof(LocalizeWithPath));
            Patch(typeof(StringExtensions), nameof(StringExtensions.Localize), new[] { s, s }, nameof(LocalizeUI));
            Patch(typeof(StringExtensions), nameof(StringExtensions.LocalizeLiteral), new[] { s }, nameof(LocalizeUI));
            try
            {
                HarmonyInstance.Patch(AccessTools.PropertySetter(typeof(Il2CppTMPro.TMP_Text), "text"), prefix: new HarmonyMethod(typeof(TradMod), nameof(SetText)));
            }
            catch (Exception e) { LoggerInstance.Warning("TMP_Text.text : " + e.Message); }
        }

        private void Patch(Type type, string method, Type[] args, string postfix)
        {
            try { HarmonyInstance.Patch(AccessTools.Method(type, method, args), postfix: new HarmonyMethod(typeof(TradMod), postfix)); }
            catch (Exception e) { LoggerInstance.Error($"{method}({args.Length}) introuvable, le jeu a peut-être été mis à jour : {e.Message}"); }
        }

        // __0 = texte anglais, __1 = identifiant. Si le jeu a déjà traduit (autre langue choisie), on ne touche à rien.
        public static void LocalizeWithPath(string __0, string __1, ref string __result)
        {
            if (string.IsNullOrEmpty(__0) || __result != __0) return;
            var fr = Translator.Data(__1, __0);
            if (fr != null) __result = fr;
        }

        public static void LocalizeUI(string __0, ref string __result)
        {
            if (string.IsNullOrEmpty(__0) || __result != __0) return;
            var fr = Translator.UI(__0) ?? Translator.Data(null, __0);
            if (fr != null) __result = fr;
        }

        public static void SetText(ref string __0)
        {
            if (string.IsNullOrEmpty(__0)) return;
            var fr = Translator.UI(__0);
            if (fr != null) __0 = fr;
        }

        public override void OnDeinitializeMelon() => Translator.WriteMissing();
    }

    internal static class Translator
    {
        private static Dictionary<string, Dictionary<string, string>> _byId = new();
        private static readonly Dictionary<string, string> _byText = new();
        private static Dictionary<string, string> _ui = new();
        private static readonly HashSet<string> _french = new();
        private static readonly Dictionary<string, string> _missing = new();
        private static string _missingFile;
        private static Task _loading;

        private static string Key(string s) => s.Replace("\r\n", "\n").Trim();

        public static void StartLoading(string dir)
        {
            // Créer un fichier "diagnostic.txt" dans le dossier French pour obtenir la liste des textes non traduits.
            if (File.Exists(Path.Combine(dir, "diagnostic.txt"))) _missingFile = Path.Combine(dir, "textes_manquants.json");
            _loading = Task.Run(() => Load(dir));
        }

        private static Dictionary<string, T> Read<T>(string file)
        {
            using var r = new JsonTextReader(new StreamReader(file, Encoding.UTF8));
            return new JsonSerializer().Deserialize<Dictionary<string, T>>(r);
        }

        private static void Load(string dir)
        {
            try
            {
                var ui = new Dictionary<string, string>();
                foreach (var p in Read<string>(Path.Combine(dir, "UITranslations.json"))) { ui[Key(p.Key)] = p.Value; _french.Add(Key(p.Value)); }
                _ui = ui;

                var byId = new Dictionary<string, Dictionary<string, string>>();
                var votes = new Dictionary<string, Dictionary<string, int>>();
                int n = 0;
                foreach (var e in Read<Dictionary<string, string>>(Path.Combine(dir, "Translations.json")))
                {
                    var m = byId[e.Key] = new Dictionary<string, string>(e.Value.Count);
                    foreach (var p in e.Value)
                    {
                        var k = Key(p.Key); m[k] = p.Value; n++; _french.Add(Key(p.Value));
                        if (!votes.TryGetValue(k, out var v)) votes[k] = v = new Dictionary<string, int>(1);
                        v.TryGetValue(p.Value, out var c); v[p.Value] = c + 1;
                    }
                }
                // Même texte anglais ailleurs dans le jeu : on prend la traduction la plus fréquente.
                foreach (var v in votes) { string best = null; int max = 0; foreach (var c in v.Value) if (c.Value > max) { max = c.Value; best = c.Key; } _byText[v.Key] = best; }
                _byId = byId;
                MelonLogger.Msg($"Traduction française chargée : {n} textes, {_ui.Count} éléments d'interface.");
            }
            catch (Exception e) { MelonLogger.Error("Chargement de la traduction impossible : " + e); }
        }

        public static string UI(string text)
        {
            _loading.Wait();
            return _ui.TryGetValue(Key(text), out var fr) ? fr : null;
        }

        public static string Data(string id, string text)
        {
            _loading.Wait();
            var k = Key(text);
            if (id != null && _byId.TryGetValue(id, out var m) && m.TryGetValue(k, out var fr)) return fr;
            if (_byText.TryGetValue(k, out fr) || _ui.TryGetValue(k, out fr)) return fr;
            if (_missingFile != null && !_french.Contains(k)) lock (_missing) _missing[k] = id ?? "";
            return null;
        }

        public static void WriteMissing()
        {
            if (_missingFile == null) return;
            lock (_missing) File.WriteAllText(_missingFile, JsonConvert.SerializeObject(_missing, Formatting.Indented));
        }
    }
}
