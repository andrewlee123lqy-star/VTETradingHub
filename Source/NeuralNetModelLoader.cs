using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Verse;

namespace VTEHub
{
    public sealed class NeuralModelInfo
    {
        public string ModelId;
        public string FileName;
        public string Persona;
        public string DisplayName;
        public string Variant;
        public string StyleId;
        public string StyleLabel;
        public string StyleLabelEn;
        public string Description;
        public NeuralPortfolioSettings Portfolio = new NeuralPortfolioSettings();
        public NeuralModel Model;
        public string Error;
        public bool Valid { get { return Model != null; } }
    }

    public sealed class NeuralStyleInfo
    {
        public string StyleId;
        public string StyleLabel;
        public string StyleLabelEn;
        public string Description;
        public int ModelCount;
    }

    // Loads Models/manifest.json and the 30 model_export.json assets.  All
    // failures are isolated per model: the account still exists and falls back
    // to RuleBasedStrategy instead of breaking settlement.
    public static class NeuralNetModelLoader
    {
        public const string ExpectedFeatureConfigHash = "84cab1842b0e6be11bcd05846e29e432f2a0c874f9ca26c6539f22aa709c34eb";
        public const int ExpectedModelCount = 30;
        public static readonly string[] ExpectedFeatureNames =
        {
            "valuation_gap", "return_1d", "return_3d", "return_7d", "volatility",
            "reported_profit_change", "inventory_gap", "cash_weight", "position_weight",
            "inventory_days", "capacity_utilization", "company_news_tone",
            "sector_news_tone", "macro_news_tone", "goods_news_tone", "goods_price_pressure"
        };

        private static readonly object Gate = new object();
        private static bool loaded;
        private static string modelsDirectory;
        public static readonly List<NeuralModelInfo> Models = new List<NeuralModelInfo>();
        public static readonly List<NeuralStyleInfo> Styles = new List<NeuralStyleInfo>();
        private static readonly Dictionary<string, NeuralModelInfo> ByModelId = new Dictionary<string, NeuralModelInfo>(StringComparer.Ordinal);
        public static string RecommendedModelId { get; private set; }

        public static void SetRoot(string rootDir)
        {
            if (!string.IsNullOrEmpty(rootDir)) modelsDirectory = Path.Combine(rootDir, "Models");
        }

        public static bool IsLoaded { get { return loaded; } }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            lock (Gate)
            {
                if (loaded) return;
                loaded = true;
                try
                {
                    LoadFromDisk();
                }
                catch (Exception ex)
                {
                    Log.Error("[VTEHub] Neural model registry failed to load: " + ex);
                }
            }
        }

        public static NeuralModelInfo Find(string modelId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(modelId)) return null;
            NeuralModelInfo info;
            return ByModelId.TryGetValue(modelId, out info) ? info : null;
        }

        public static NeuralModelInfo FindByPersona(string persona)
        {
            EnsureLoaded();
            for (int i = 0; i < Models.Count; i++)
                if (string.Equals(Models[i].Persona, persona, StringComparison.Ordinal)) return Models[i];
            return null;
        }

        private static void LoadFromDisk()
        {
            if (string.IsNullOrEmpty(modelsDirectory))
            {
                Log.Error("[VTEHub] Neural model directory is not configured");
                return;
            }
            string manifestPath = Path.Combine(modelsDirectory, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                Log.Error("[VTEHub] Missing neural model manifest: " + manifestPath);
                return;
            }
            Dictionary<string, object> manifest = MiniJson.AsObject(MiniJson.Parse(File.ReadAllText(manifestPath, Encoding.UTF8)), "manifest");
            object recommended;
            if (manifest.TryGetValue("recommended", out recommended)) RecommendedModelId = recommended as string;
            List<object> entries = MiniJson.AsList(manifest["models"], "manifest.models");
            foreach (object raw in entries)
            {
                NeuralModelInfo info = ParseManifestEntry(MiniJson.AsObject(raw, "manifest.models[]"));
                if (info == null) continue;
                Models.Add(info);
                if (!string.IsNullOrEmpty(info.ModelId)) ByModelId[info.ModelId] = info;
                if (string.IsNullOrEmpty(info.ModelId)) info.Error = "missing model_id";
                else LoadModel(info);
            }
            object styleGroups;
            if (manifest.TryGetValue("style_groups", out styleGroups))
            {
                foreach (object raw in MiniJson.AsList(styleGroups, "manifest.style_groups"))
                {
                    Dictionary<string, object> group = MiniJson.AsObject(raw, "style_groups[]");
                    Styles.Add(new NeuralStyleInfo
                    {
                        StyleId = MiniJson.GetString(group, "style_id"),
                        StyleLabel = MiniJson.GetString(group, "style_label"),
                        StyleLabelEn = MiniJson.GetString(group, "style_label_en"),
                        Description = MiniJson.GetString(group, "description"),
                        ModelCount = (int)MiniJson.GetNumber(group, "model_count", 0)
                    });
                }
            }
            if (Styles.Count == 0)
            {
                // Derive style groups from the manifest order when style_groups is absent.
                foreach (NeuralModelInfo info in Models)
                {
                    NeuralStyleInfo style = Styles.Find(s => s.StyleId == info.StyleId);
                    if (style == null)
                    {
                        style = new NeuralStyleInfo
                        {
                            StyleId = info.StyleId, StyleLabel = info.StyleLabel,
                            StyleLabelEn = info.StyleLabelEn, Description = info.Description
                        };
                        Styles.Add(style);
                    }
                    style.ModelCount++;
                }
            }
            int valid = 0;
            foreach (NeuralModelInfo info in Models) if (info.Valid) valid++;
            Log.Message("[VTEHub] Neural models: loaded " + valid + "/" + Models.Count + " across " + Styles.Count
                        + " style groups (expected " + ExpectedModelCount + ")." + (RecommendedModelId == null ? "" : " Recommended=" + RecommendedModelId));
            if (Models.Count != ExpectedModelCount)
                Log.Warning("[VTEHub] Expected " + ExpectedModelCount + " neural models but manifest listed " + Models.Count);
        }

        private static NeuralModelInfo ParseManifestEntry(Dictionary<string, object> entry)
        {
            NeuralModelInfo info = new NeuralModelInfo
            {
                Persona = MiniJson.GetString(entry, "persona"),
                ModelId = MiniJson.GetString(entry, "model_id"),
                FileName = MiniJson.GetString(entry, "file"),
                DisplayName = MiniJson.GetString(entry, "display_name"),
                Variant = MiniJson.GetString(entry, "variant"),
                StyleId = MiniJson.GetString(entry, "style_id"),
                StyleLabel = MiniJson.GetString(entry, "style_label"),
                StyleLabelEn = MiniJson.GetString(entry, "style_label_en"),
                Description = MiniJson.GetString(entry, "description")
            };
            if (string.IsNullOrEmpty(info.DisplayName)) info.DisplayName = info.ModelId;
            if (string.IsNullOrEmpty(info.StyleLabel)) info.StyleLabel = info.StyleId;
            if (string.IsNullOrEmpty(info.FileName) && !string.IsNullOrEmpty(info.Persona)) info.FileName = info.Persona + "_model_export.json";
            object portfolio;
            if (entry.TryGetValue("portfolio", out portfolio))
            {
                try { info.Portfolio = ParsePortfolio(MiniJson.AsObject(portfolio, "portfolio")); }
                catch (Exception ex) { info.Error = "portfolio: " + ex.Message; }
            }
            return info;
        }

        private static NeuralPortfolioSettings ParsePortfolio(Dictionary<string, object> node)
        {
            NeuralPortfolioSettings p = new NeuralPortfolioSettings
            {
                TopK = (int)MiniJson.GetNumber(node, "top_k", 2),
                TargetWeight = (float)MiniJson.GetNumber(node, "target_weight", 0.40),
                ScoreThreshold = (float)MiniJson.GetNumber(node, "score_threshold", 0.50),
                Deadzone = (float)MiniJson.GetNumber(node, "deadzone", 0.05)
            };
            if (p.TopK < 1 || p.TopK > 5) throw new ArgumentException("top_k outside 1..5");
            if (!(p.TargetWeight > 0f && p.TargetWeight <= 0.40f)) throw new ArgumentException("target_weight outside (0,0.40]");
            if (!(p.ScoreThreshold >= 0f && p.ScoreThreshold <= 1f)) throw new ArgumentException("score_threshold outside [0,1]");
            if (!(p.Deadzone >= 0f && p.Deadzone <= 0.5f)) throw new ArgumentException("deadzone outside [0,0.5]");
            return p;
        }

        private static void LoadModel(NeuralModelInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.FileName) || string.IsNullOrEmpty(modelsDirectory)) return;
            string path = Path.Combine(modelsDirectory, info.FileName);
            try
            {
                if (!File.Exists(path))
                {
                    info.Error = "missing model file " + info.FileName;
                    Log.WarningOnce("[VTEHub] Neural model " + info.ModelId + " fallback: " + info.Error, HashId(info.ModelId));
                    return;
                }
                Dictionary<string, object> root = MiniJson.AsObject(MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8)), "model");
                string modelId = MiniJson.GetString(root, "model_id");
                if (!string.IsNullOrEmpty(info.ModelId) && !string.Equals(modelId, info.ModelId, StringComparison.Ordinal))
                    throw new ArgumentException("model_id mismatch (" + modelId + " vs " + info.ModelId + ")");
                info.ModelId = modelId;
                if (info.ModelId != null && !ByModelId.ContainsKey(info.ModelId)) ByModelId[info.ModelId] = info;
                if (!string.Equals(MiniJson.GetString(root, "action_mode"), "continuous", StringComparison.Ordinal))
                    throw new ArgumentException("action_mode must be continuous");
                if (!string.Equals(MiniJson.GetString(root, "output_activation"), "sigmoid", StringComparison.Ordinal))
                    throw new ArgumentException("output_activation must be sigmoid");
                string hash = MiniJson.GetString(root, "feature_config_hash");
                if (!string.Equals(hash, ExpectedFeatureConfigHash, StringComparison.Ordinal))
                    throw new ArgumentException("feature_config_hash mismatch");
                List<object> featureNames = MiniJson.AsList(root["feature_names"], "feature_names");
                if (featureNames.Count != ExpectedFeatureNames.Length)
                    throw new ArgumentException("feature_names count mismatch");
                string[] names = new string[featureNames.Count];
                for (int i = 0; i < names.Length; i++)
                {
                    names[i] = featureNames[i] as string;
                    if (!string.Equals(names[i], ExpectedFeatureNames[i], StringComparison.Ordinal))
                        throw new ArgumentException("feature_names order mismatch at " + i);
                }
                Dictionary<string, object> pre = MiniJson.AsObject(root["preprocessing"], "preprocessing");
                List<object> meanList = MiniJson.AsList(pre["mean"], "mean");
                List<object> stdList = MiniJson.AsList(pre["std"], "std");
                if (meanList.Count != names.Length || stdList.Count != names.Length)
                    throw new ArgumentException("mean/std width mismatch");
                float[] mean = new float[names.Length];
                float[] std = new float[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    double m = MiniJson.GetNumber(meanList[i], "mean[]");
                    double s = MiniJson.GetNumber(stdList[i], "std[]");
                    if (double.IsNaN(m) || double.IsInfinity(m) || !(s > 0d) || double.IsInfinity(s))
                        throw new ArgumentException("invalid preprocessing at " + i);
                    mean[i] = (float)m;
                    std[i] = (float)s;
                }
                bool[] zero = new bool[names.Length];
                object zeroRaw;
                if (pre.TryGetValue("zero_channels", out zeroRaw))
                {
                    foreach (object item in MiniJson.AsList(zeroRaw, "zero_channels"))
                    {
                        int channel = (int)MiniJson.GetNumber(item, "zero_channels[]");
                        if (channel < 0 || channel >= zero.Length) throw new ArgumentException("zero channel out of range");
                        zero[channel] = true;
                    }
                }
                List<object> layerList = MiniJson.AsList(root["layers"], "layers");
                if (layerList.Count == 0) throw new ArgumentException("layers missing");
                List<NeuralLayer> layers = new List<NeuralLayer>();
                int expectedIn = names.Length;
                for (int layerIndex = 0; layerIndex < layerList.Count; layerIndex++)
                {
                    Dictionary<string, object> layerNode = MiniJson.AsObject(layerList[layerIndex], "layers[]");
                    if (!string.Equals(MiniJson.GetString(layerNode, "type"), "dense", StringComparison.Ordinal))
                        throw new ArgumentException("layer " + layerIndex + " is not dense");
                    int inFeatures = (int)MiniJson.GetNumber(layerNode, "in_features", 0);
                    int outFeatures = (int)MiniJson.GetNumber(layerNode, "out_features", 0);
                    if (inFeatures != expectedIn || outFeatures <= 0)
                        throw new ArgumentException("layer " + layerIndex + " shape mismatch");
                    string activation = MiniJson.GetString(layerNode, "activation");
                    if (activation != "tanh" && activation != "relu" && activation != "sigmoid" && activation != "linear")
                        throw new ArgumentException("layer " + layerIndex + " unsupported activation " + activation);
                    List<object> weightRows = MiniJson.AsList(layerNode["weights"], "weights");
                    if (weightRows.Count != inFeatures) throw new ArgumentException("layer " + layerIndex + " weight rows mismatch");
                    float[] weights = new float[inFeatures * outFeatures];
                    for (int r = 0; r < inFeatures; r++)
                    {
                        List<object> weightRow = MiniJson.AsList(weightRows[r], "weights[]");
                        if (weightRow.Count != outFeatures) throw new ArgumentException("layer " + layerIndex + " weight columns mismatch");
                        for (int c = 0; c < outFeatures; c++)
                            weights[r * outFeatures + c] = (float)MiniJson.GetNumber(weightRow[c], "weight");
                    }
                    List<object> biasList = MiniJson.AsList(layerNode["bias"], "bias");
                    if (biasList.Count != outFeatures) throw new ArgumentException("layer " + layerIndex + " bias mismatch");
                    float[] bias = new float[outFeatures];
                    for (int j = 0; j < outFeatures; j++) bias[j] = (float)MiniJson.GetNumber(biasList[j], "bias");
                    layers.Add(new NeuralLayer
                    {
                        InFeatures = inFeatures, OutFeatures = outFeatures, Weights = weights,
                        Bias = bias, Activation = activation
                    });
                    expectedIn = outFeatures;
                }
                if (expectedIn != 1) throw new ArgumentException("output layer must have one output");
                if (layers[layers.Count - 1].Activation != "sigmoid")
                    throw new ArgumentException("last layer must be sigmoid");
                if (info.Error != null) throw new ArgumentException(info.Error);
                info.Model = new NeuralModel
                {
                    ModelId = info.ModelId, FeatureConfigHash = hash, FeatureNames = names,
                    Mean = mean, Std = std, ZeroChannels = zero, Layers = layers,
                    Portfolio = info.Portfolio
                };
                info.Error = null;
            }
            catch (Exception ex)
            {
                info.Model = null;
                info.Error = ex.Message;
                Log.WarningOnce("[VTEHub] Neural model " + (info.ModelId ?? info.FileName) + " invalid; will fall back to rule strategy: " + ex.Message,
                    HashId(info.ModelId ?? info.FileName ?? "unknown"));
            }
        }

        private static int HashId(string value)
        {
            unchecked
            {
                int hash = 190337600;
                if (value != null) for (int i = 0; i < value.Length; i++) hash = hash * 31 + value[i];
                return hash;
            }
        }

        // Minimal JSON reader/writer-free parser for the model assets.  Supports
        // objects, arrays, strings (including \u escapes), numbers, bool and null.
        internal static class MiniJson
        {
            public static object Parse(string text)
            {
                if (text == null) throw new ArgumentNullException("text");
                int index = 0;
                object value = ParseValue(text, ref index);
                SkipWhitespace(text, ref index);
                if (index != text.Length) throw new FormatException("Unexpected trailing JSON content at " + index);
                return value;
            }

            public static Dictionary<string, object> AsObject(object value, string context)
            {
                Dictionary<string, object> obj = value as Dictionary<string, object>;
                if (obj == null) throw new FormatException(context + " is not an object");
                return obj;
            }

            public static List<object> AsList(object value, string context)
            {
                List<object> list = value as List<object>;
                if (list == null) throw new FormatException(context + " is not an array");
                return list;
            }

            public static string GetString(Dictionary<string, object> obj, string key)
            {
                object value;
                if (!obj.TryGetValue(key, out value) || value == null) return null;
                string text = value as string;
                if (text == null) throw new FormatException(key + " is not a string");
                return text;
            }

            public static double GetNumber(Dictionary<string, object> obj, string key, double fallback)
            {
                object value;
                return obj.TryGetValue(key, out value) ? GetNumber(value, key) : fallback;
            }

            public static double GetNumber(object value, string context)
            {
                if (value is double) return (double)value;
                if (value is int) return (int)value;
                throw new FormatException(context + " is not a number");
            }

            private static object ParseValue(string text, ref int index)
            {
                SkipWhitespace(text, ref index);
                if (index >= text.Length) throw new FormatException("Unexpected end of JSON");
                char c = text[index];
                if (c == '{') return ParseObject(text, ref index);
                if (c == '[') return ParseArray(text, ref index);
                if (c == '"') return ParseString(text, ref index);
                if (c == 't' && Match(text, ref index, "true")) return true;
                if (c == 'f' && Match(text, ref index, "false")) return false;
                if (c == 'n' && Match(text, ref index, "null")) return null;
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(text, ref index);
                throw new FormatException("Unexpected JSON character '" + c + "' at " + index);
            }

            private static Dictionary<string, object> ParseObject(string text, ref int index)
            {
                Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
                index++;
                SkipWhitespace(text, ref index);
                if (index < text.Length && text[index] == '}') { index++; return result; }
                while (true)
                {
                    SkipWhitespace(text, ref index);
                    if (index >= text.Length || text[index] != '"') throw new FormatException("Expected object key at " + index);
                    string key = ParseString(text, ref index);
                    SkipWhitespace(text, ref index);
                    if (index >= text.Length || text[index] != ':') throw new FormatException("Expected ':' at " + index);
                    index++;
                    result[key] = ParseValue(text, ref index);
                    SkipWhitespace(text, ref index);
                    if (index >= text.Length) throw new FormatException("Unexpected end of object");
                    char next = text[index++];
                    if (next == '}') break;
                    if (next != ',') throw new FormatException("Expected ',' or '}' at " + (index - 1));
                }
                return result;
            }

            private static List<object> ParseArray(string text, ref int index)
            {
                List<object> result = new List<object>();
                index++;
                SkipWhitespace(text, ref index);
                if (index < text.Length && text[index] == ']') { index++; return result; }
                while (true)
                {
                    result.Add(ParseValue(text, ref index));
                    SkipWhitespace(text, ref index);
                    if (index >= text.Length) throw new FormatException("Unexpected end of array");
                    char next = text[index++];
                    if (next == ']') break;
                    if (next != ',') throw new FormatException("Expected ',' or ']' at " + (index - 1));
                }
                return result;
            }

            private static string ParseString(string text, ref int index)
            {
                StringBuilder builder = new StringBuilder();
                index++;
                while (index < text.Length)
                {
                    char c = text[index++];
                    if (c == '"') return builder.ToString();
                    if (c != '\\') { builder.Append(c); continue; }
                    if (index >= text.Length) throw new FormatException("Unterminated escape");
                    char esc = text[index++];
                    switch (esc)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (index + 4 > text.Length) throw new FormatException("Bad unicode escape");
                            string hex = text.Substring(index, 4);
                            builder.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            index += 4;
                            break;
                        default: throw new FormatException("Unsupported escape \\" + esc);
                    }
                }
                throw new FormatException("Unterminated string");
            }

            private static double ParseNumber(string text, ref int index)
            {
                int start = index;
                if (text[index] == '-') index++;
                while (index < text.Length && char.IsDigit(text[index])) index++;
                if (index < text.Length && text[index] == '.')
                {
                    index++;
                    while (index < text.Length && char.IsDigit(text[index])) index++;
                }
                if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
                {
                    index++;
                    if (index < text.Length && (text[index] == '+' || text[index] == '-')) index++;
                    while (index < text.Length && char.IsDigit(text[index])) index++;
                }
                return double.Parse(text.Substring(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private static bool Match(string text, ref int index, string token)
            {
                if (index + token.Length > text.Length || string.CompareOrdinal(text, index, token, 0, token.Length) != 0)
                    return false;
                index += token.Length;
                return true;
            }

            private static void SkipWhitespace(string text, ref int index)
            {
                while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            }
        }
    }
}
