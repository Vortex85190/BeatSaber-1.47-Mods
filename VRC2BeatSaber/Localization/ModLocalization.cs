using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Localization
{
    /// <summary>
    /// Lightweight zero-dependency multilingual localization engine for Beat Saber 1.40.8.
    /// Automatically matches Beat Saber's selected in-game language (BGLib.Polyglot.Localization)
    /// or the player's OS language when PluginConfig.Language == "Auto", enforces single-line
    /// ellipsis on all setting labels & dropdown values so text NEVER wraps/overlaps in BSML,
    /// and supports live switching across EN, FR, JA, DE, ES, KO.
    /// </summary>
    public static class ModLocalization
    {
        public static readonly List<object> LanguageChoices = new List<object>
        {
            "Auto",
            "English",
            "Français",
            "日本語",
            "Deutsch",
            "Español",
            "한국어"
        };

        // Maps each TMP_Text instance to its original canonical BSML label without leaking destroyed UI objects.
        private static readonly ConditionalWeakTable<object, string> OriginalLabelMap = new ConditionalWeakTable<object, string>();

        private static bool _polyglotChecked;
        private static PropertyInfo _polyglotInstanceProp;
        private static PropertyInfo _polyglotSelectedLangProp;

        public static string CurrentLanguageCode => ResolveLanguageCode(PluginConfig.Instance?.Language ?? "Auto");

        public static string ResolveLanguageCode(string configuredLanguage)
        {
            if (!string.IsNullOrWhiteSpace(configuredLanguage) &&
                !configuredLanguage.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizeLanguageName(configuredLanguage);
            }

            // 1. Beat Saber's own in-game language setting (BGLib.Polyglot.Localization.Instance.SelectedLanguage)
            string bsLang = TryGetBeatSaberLanguageName();
            if (!string.IsNullOrEmpty(bsLang))
                return NormalizeLanguageName(bsLang);

            // 2. Unity OS language
            try
            {
                switch (Application.systemLanguage)
                {
                    case SystemLanguage.French: return "fr";
                    case SystemLanguage.Japanese: return "ja";
                    case SystemLanguage.German: return "de";
                    case SystemLanguage.Spanish: return "es";
                    case SystemLanguage.Korean: return "ko";
                    case SystemLanguage.English: return "en";
                }
            }
            catch { }

            // 3. .NET UI culture fallback
            string iso = CultureInfo.CurrentUICulture?.TwoLetterISOLanguageName?.ToLowerInvariant();
            if (iso == "fr" || iso == "ja" || iso == "de" || iso == "es" || iso == "ko")
                return iso;

            return "en";
        }

        public static string NormalizeLanguageName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "en";
            string s = raw.Trim().ToLowerInvariant();
            if (s == "fr" || s.StartsWith("fr") || s.Contains("fran")) return "fr";
            if (s == "ja" || s == "jp" || s.StartsWith("jap") || s.Contains("日本")) return "ja";
            if (s == "de" || s.StartsWith("ger") || s.StartsWith("deu")) return "de";
            if (s == "es" || s.StartsWith("spa") || s.StartsWith("esp")) return "es";
            if (s == "ko" || s.StartsWith("kor") || s == "kr" || s.Contains("한국")) return "ko";
            return "en";
        }

        private static string TryGetBeatSaberLanguageName()
        {
            try
            {
                if (!_polyglotChecked)
                {
                    _polyglotChecked = true;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (!asm.GetName().Name.Contains("Polyglot")) continue;
                        var locType = asm.GetType("BGLib.Polyglot.Localization") ?? asm.GetType("Polyglot.Localization");
                        if (locType == null) continue;
                        _polyglotInstanceProp = locType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                        if (_polyglotInstanceProp != null)
                            _polyglotSelectedLangProp = _polyglotInstanceProp.PropertyType.GetProperty("SelectedLanguage", BindingFlags.Public | BindingFlags.Instance);
                        break;
                    }
                }

                if (_polyglotInstanceProp != null && _polyglotSelectedLangProp != null)
                {
                    object inst = _polyglotInstanceProp.GetValue(null, null);
                    if (inst != null)
                    {
                        object lang = _polyglotSelectedLangProp.GetValue(inst, null);
                        if (lang != null) return lang.ToString();
                    }
                }
            }
            catch { }
            return null;
        }

        public static string T(string key) => TranslateForLanguage(key, CurrentLanguageCode);

        public static string Fmt(string key, params object[] args)
        {
            string fmt = T(key);
            try { return string.Format(fmt, args); }
            catch { return fmt; }
        }

        public static string TranslateForLanguage(string key, string langCode)
        {
            if (string.IsNullOrEmpty(key)) return key;
            if (!Strings.TryGetValue(key, out var entry)) return key;

            string code = NormalizeLanguageName(langCode);
            switch (code)
            {
                case "fr": return entry.fr ?? entry.en ?? key;
                case "ja": return entry.ja ?? entry.en ?? key;
                case "de": return entry.de ?? entry.en ?? key;
                case "es": return entry.es ?? entry.en ?? key;
                case "ko": return entry.ko ?? entry.en ?? key;
                default:   return entry.en ?? key;
            }
        }

        /// <summary>
        /// Translates all BSML labels under a root GameObject, remembers canonical keys for live
        /// language switching, AND enforces single-line ellipsis on setting labels & dropdown values
        /// so long device names (like microphones) or translated labels NEVER wrap and overlap adjacent rows!
        /// </summary>
        public static void LocalizeHierarchy(Transform root)
        {
            if (root == null) return;
            string code = CurrentLanguageCode;
            var texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var tmp = texts[i];
                if (tmp == null) continue;

                // Prevent any setting label or dropdown value (e.g. long microphone names) from wrapping over neighbors!
                string goName = tmp.gameObject.name;
                bool allowWrap = goName.Equals("cal-feedback-text", StringComparison.OrdinalIgnoreCase)
                              || goName.Equals("quick-status-text", StringComparison.OrdinalIgnoreCase);
                if (!allowWrap)
                {
                    tmp.enableWordWrapping = false;
                    tmp.overflowMode = TextOverflowModes.Ellipsis;
                }
                else
                {
                    tmp.enableWordWrapping = true;
                    tmp.overflowMode = TextOverflowModes.Ellipsis;
                }

                if (!OriginalLabelMap.TryGetValue(tmp, out string canonical))
                {
                    string cur = tmp.text;
                    if (string.IsNullOrEmpty(cur)) continue;
                    string trimmed = cur.Trim();
                    if (!Strings.ContainsKey(trimmed)) continue;
                    canonical = trimmed;
                    OriginalLabelMap.Add(tmp, canonical);
                }

                string translated = TranslateForLanguage(canonical, code);
                if (tmp.text != translated)
                    tmp.text = translated;
            }
        }

        private readonly struct Entry
        {
            public readonly string en, fr, ja, de, es, ko;
            public Entry(string en, string fr, string ja, string de, string es, string ko)
            {
                this.en = en; this.fr = fr; this.ja = ja; this.de = de; this.es = es; this.ko = ko;
            }
        }

        private static readonly Dictionary<string, Entry> Strings = new Dictionary<string, Entry>(StringComparer.Ordinal)
        {
            // --- Tabs ---
            ["Avatars"] = new Entry("Avatars", "Avatars", "アバター", "Avatare", "Avatares", "아바타"),
            ["Calibration"] = new Entry("Calibration", "Calibration", "調整", "Kalibrierung", "Calibración", "보정"),
            ["Voix & Visage"] = new Entry("Voice & Face", "Voix & Visage", "音声・表情", "Stimme & Gesicht", "Voz y Rostro", "음성・표정"),
            ["PhysBones & Visuel"] = new Entry("PhysBones & Visual", "PhysBones & Visuel", "物理・映像", "PhysBones & Grafik", "PhysBones & Visual", "물리・그래픽"),

            // --- Tab 1: Avatars ---
            ["Langue / Language"] = new Entry("Language", "Langue", "言語 (Language)", "Sprache", "Idioma", "언어 (Language)"),
            ["Activer VRC2BeatSaber"] = new Entry("Enable VRC2BeatSaber", "Activer VRC2BeatSaber", "VRC2BeatSaber を有効化", "VRC2BeatSaber aktivieren", "Activar VRC2BeatSaber", "VRC2BeatSaber 활성화"),
            ["Visible dans le casque VR"] = new Entry("Visible in VR Headset", "Visible dans le casque VR", "VRヘッドセットで表示", "Im VR-Headset sichtbar", "Visible en visor VR", "VR 헤드셋에서 표시"),
            ["Auto-désactiver CustomAvatars"] = new Entry("Auto-disable CustomAvatars", "Auto-désactiver CustomAvatars", "CustomAvatars 自動無効化", "CustomAvatars auto-aus", "Auto-apagar CustomAvatars", "CustomAvatars 자동 끄기"),
            ["Avatar (.vrcbs)"] = new Entry("Avatar (.vrcbs)", "Avatar (.vrcbs)", "アバター (.vrcbs)", "Avatar (.vrcbs)", "Avatar (.vrcbs)", "아바타 (.vrcbs)"),
            ["Avatar avec Queue"] = new Entry("Avatar Has Tail", "Avatar avec Queue", "尻尾ありアバター", "Avatar mit Schweif", "Avatar con Cola", "꼬리 있는 아바타"),
            ["Avatar avec Ailes"] = new Entry("Avatar Has Wings", "Avatar avec Ailes", "翼ありアバター", "Avatar mit Flügeln", "Avatar con Alas", "날개 있는 아바타"),
            ["Recharger la liste"] = new Entry("Reload List", "Recharger la liste", "リスト更新", "Liste neu laden", "Recargar lista", "목록 새로고침"),
            ["Miroir 3D (Menu)"] = new Entry("3D Mirror (Menu)", "Miroir 3D (Menu)", "3Dミラー (メニュー)", "3D-Spiegel (Menü)", "Espejo 3D (Menú)", "3D 거울 (메뉴)"),

            // --- Tab 2: Calibration ---
            ["Calibrer T-Pose (4s)"] = new Entry("Calibrate T-Pose (4s)", "Calibrer T-Pose (4s)", "Tポーズ自動調整 (4秒)", "T-Pose kalibrieren (4s)", "Calibrar T-Pose (4s)", "T포즈 자동 보정 (4초)"),
            ["Reset"] = new Entry("Reset", "Reset", "リセット", "Reset", "Reset", "초기화"),
            ["Mode de calibration"] = new Entry("Calibration Mode", "Mode de calibration", "調整モード", "Kalibrierungsmodus", "Modo de calibración", "보정 모드"),
            ["Taille globale"] = new Entry("Global Height Scale", "Taille globale", "全体身長スケール", "Globale Größe", "Escala de altura", "전체 키 배율"),
            ["Longueur des bras"] = new Entry("Arm Length Scale", "Longueur des bras", "腕の長さスケール", "Armlänge", "Longitud de brazos", "팔 길이 배율"),
            ["Décalage Sol (m)"] = new Entry("Floor Offset (m)", "Décalage Sol (m)", "床の高さ (m)", "Boden-Offset (m)", "Desfase suelo (m)", "바닥 높이 (m)"),
            ["Corps Avant / Arrière (m)"] = new Entry("Body Forward / Back (m)", "Corps Avant / Arrière (m)", "体の前後位置 (m)", "Körper Vor/Zurück (m)", "Cuerpo Adel/Atrás (m)", "몸통 앞/뒤 (m)"),
            ["Animation de marche"] = new Entry("Leg Walk Animation", "Animation de marche", "脚の歩行アニメ", "Laufanimation", "Animación de caminata", "다리 걷기 애니메이션"),
            ["Bras adaptatifs (collés sabres)"] = new Entry("Dynamic Arm Reach (Sabers)", "Bras adaptatifs (collés sabres)", "腕の自動伸縮 (セイバー追従)", "Dynamische Armlänge", "Alcance dinámico brazos", "팔 길이 자동 조절"),
            ["Aligner paume sur sabre"] = new Entry("Align Palm to Saber", "Aligner paume sur sabre", "手のひらを柄に合わせる", "Handfläche am Saber", "Alinear palma al sable", "손바닥 세이버 정렬"),
            ["Fermer mains sur sabres"] = new Entry("Close Hands on Sabers", "Fermer mains sur sabres", "セイバーを握る", "Hände schließen", "Cerrar manos en sables", "세이버 손 쥐기"),
            ["Fermeture des doigts"] = new Entry("Finger Grip Strength", "Fermeture des doigts", "指の握り強さ", "Fingergriff-Stärke", "Fuerza de agarre", "손가락 쥐기 강도"),
            ["Mains Avant / Arrière (m)"] = new Entry("Hands Forward / Back (m)", "Mains Avant / Arrière (m)", "手の前後 (m)", "Hände Vor/Zurück (m)", "Manos Adel/Atrás (m)", "손 앞/뒤 (m)"),
            ["Mains Haut / Bas (m)"] = new Entry("Hands Up / Down (m)", "Mains Haut / Bas (m)", "手の上下 (m)", "Hände Hoch/Runter (m)", "Manos Arriba/Abajo (m)", "손 위/아래 (m)"),
            ["Mains Écartement (m)"] = new Entry("Hands Side Offset (m)", "Mains Écartement (m)", "手の左右 (m)", "Hände Seite (m)", "Manos Lateral (m)", "손 좌/우 (m)"),
            ["Rotation Poignets (Roll °)"] = new Entry("Wrist Roll (°)", "Rotation Poignets (Roll °)", "手首ロール (°)", "Handgelenk-Roll (°)", "Muñecas Roll (°)", "손목 Roll (°)"),
            ["Inclinaison Poignets (Pitch °)"] = new Entry("Wrist Pitch (°)", "Inclinaison Poignets (Pitch °)", "手首ピッチ (°)", "Handgelenk-Pitch (°)", "Muñecas Pitch (°)", "손목 Pitch (°)"),

            // --- Tab 3: Voice & Face ---
            ["Bouche micro (LipSync)"] = new Entry("Mic LipSync", "Bouche micro (LipSync)", "マイクリップシンク", "Mikrofon-LipSync", "LipSync micrófono", "마이크 립싱크"),
            ["Microphone"] = new Entry("Microphone", "Microphone", "マイク", "Mikrofon", "Micrófono", "마이크"),
            ["Sensibilité micro"] = new Entry("Mic Sensitivity", "Sensibilité micro", "マイク感度", "Mikrofon-Empfindl.", "Sensibilidad micro", "마이크 감도"),
            ["Seuil anti-bruit"] = new Entry("Noise Gate Threshold", "Seuil anti-bruit", "ノイズゲート", "Rauschunterdrückung", "Umbral de ruido", "노이즈 게이트"),
            ["Actualiser micros"] = new Entry("Refresh Mics", "Actualiser micros", "マイク更新", "Mikros neu laden", "Actualizar micros", "마이크 새로고침"),
            ["Clignement auto des yeux"] = new Entry("Auto Eye Blink", "Clignement auto des yeux", "自動まばたき", "Auto-Blinzeln", "Parpadeo automático", "자동 눈 깜빡임"),

            // --- Tab 4: PhysBones & Visual ---
            ["PhysBones corps entier"] = new Entry("Full-Body PhysBones", "PhysBones corps entier", "全身 PhysBones", "Ganzkörper-PhysBones", "PhysBones completos", "전신 PhysBones"),
            ["Intensité PhysBones"] = new Entry("PhysBones Intensity", "Intensité PhysBones", "PhysBones 強度", "PhysBones-Intensität", "Intensidad PhysBones", "PhysBones 강도"),
            ["Gravité PhysBones"] = new Entry("PhysBones Gravity", "Gravité PhysBones", "PhysBones 重力", "PhysBones-Schwerkraft", "Gravedad PhysBones", "PhysBones 중력"),
            ["Colliders PhysBones"] = new Entry("PhysBones Colliders", "Colliders PhysBones", "PhysBones コライダー", "PhysBones-Collider", "Colliders PhysBones", "PhysBones 콜라이더"),
            ["Collision sol de la queue"] = new Entry("Tail Floor Collision", "Collision sol de la queue", "尻尾の床コリジョン", "Schweif-Bodenkollision", "Colisión suelo cola", "꼬리 바닥 충돌"),
            ["Queue : Position & Ondulation"] = new Entry("Tail: Position & Auto-Wag", "Queue : Position & Ondulation", "尻尾：位置・自動揺れ", "Schweif: Position & Wedeln", "Cola: Posición & Onda", "꼬리: 위치・흔들기"),
            ["Reset Queue"] = new Entry("Reset Tail", "Reset Queue", "尻尾リセット", "Schweif Reset", "Reset Cola", "꼬리 초기화"),
            ["Hauteur Queue (- Bas / + Haut °)"] = new Entry("Tail Height (- Down / + Up °)", "Hauteur Queue (- Bas / + Haut °)", "尻尾の高さ (-下/+上 °)", "Schweif-Höhe (°)", "Altura Cola (°)", "꼬리 높이 (°)"),
            ["Direction Queue (- G / + D °)"] = new Entry("Tail Yaw (- Left / + Right °)", "Direction Queue (- G / + D °)", "尻尾の向き (-左/+右 °)", "Schweif-Richtung (°)", "Dirección Cola (°)", "꼬리 방향 (°)"),
            ["Ondulation auto de la queue"] = new Entry("Auto Tail Wag", "Ondulation auto de la queue", "尻尾の自動揺れ", "Auto-Schweifwedeln", "Ondulación auto cola", "꼬리 자동 흔들기"),
            ["Vitesse ondulation (cycles/s)"] = new Entry("Wag Speed (cycles/s)", "Vitesse ondulation (cycles/s)", "揺れ速度 (回/秒)", "Wedel-Tempo (Z/s)", "Velocidad onda (c/s)", "흔들기 속도 (회/초)"),
            ["Balancement G / D (°)"] = new Entry("Wag Left / Right (°)", "Balancement G / D (°)", "左右の振れ幅 (°)", "Wedeln L/R (°)", "Balanceo Izq/Der (°)", "좌/우 흔들기 (°)"),
            ["Balancement Haut / Bas (°)"] = new Entry("Wag Up / Down (°)", "Balancement Haut / Bas (°)", "上下の振れ幅 (°)", "Wedeln Auf/Ab (°)", "Balanceo Arr/Abj (°)", "위/아래 흔들기 (°)"),
            ["Ailes : Position & Battement"] = new Entry("Wings: Position & Flap", "Ailes : Position & Battement", "翼：位置・羽ばたき", "Flügel: Position & Schlag", "Alas: Posición & Aleteo", "날개: 위치・날갯짓"),
            ["Reset Ailes"] = new Entry("Reset Wings", "Reset Ailes", "翼リセット", "Flügel Reset", "Reset Alas", "날개 초기화"),
            ["Ouverture Ailes (- Pli / + Ouv °)"] = new Entry("Wing Spread (- Fold / + Open °)", "Ouverture Ailes (- Pli / + Ouv °)", "翼の開き (-畳/+開 °)", "Flügelöffnung (°)", "Apertura Alas (°)", "날개 펼침 (°)"),
            ["Hauteur Ailes (- Bas / + Haut °)"] = new Entry("Wing Height (- Down / + Up °)", "Hauteur Ailes (- Bas / + Haut °)", "翼の高さ (-下/+上 °)", "Flügelhöhe (°)", "Altura Alas (°)", "날개 높이 (°)"),
            ["Battement auto des ailes"] = new Entry("Auto Wing Flapping", "Battement auto des ailes", "翼の自動羽ばたき", "Auto-Flügelschlag", "Aleteo auto alas", "날개 자동 날갯짓"),
            ["Vitesse battement (cycles/s)"] = new Entry("Wing Flap Speed (cycles/s)", "Vitesse battement (cycles/s)", "羽ばたき速度 (回/秒)", "Flügel-Tempo (Z/s)", "Velocidad aleteo (c/s)", "날갯짓 속도 (회/초)"),
            ["Amplitude battement (°)"] = new Entry("Wing Flap Amplitude (°)", "Amplitude battement (°)", "羽ばたき幅 (°)", "Flügel-Amplitude (°)", "Amplitud aleteo (°)", "날갯짓 폭 (°)"),
            ["Qualité Avatar & Miroir"] = new Entry("Avatar & Mirror Quality", "Qualité Avatar & Miroir", "アバター・鏡の品質", "Avatar- & Spiegelqual.", "Calidad Avatar y Espejo", "아바타・거울 품질"),
            ["AudioLink (musique des maps)"] = new Entry("AudioLink (Map Music)", "AudioLink (musique des maps)", "AudioLink (楽曲連動)", "AudioLink (Map-Musik)", "AudioLink (Música)", "AudioLink (음악 반응)"),
            ["Intensité AudioLink"] = new Entry("AudioLink Intensity", "Intensité AudioLink", "AudioLink 強度", "AudioLink-Intensität", "Intensidad AudioLink", "AudioLink 강도"),
            ["Visible en 1ère personne"] = new Entry("Visible in 1st Person", "Visible en 1ère personne", "一人称で体を表示", "In 1st-Person sichtbar", "Visible en 1ª persona", "1인칭 몸 표시"),
            ["Masquer tête 1ère pers. (Camera2)"] = new Entry("Hide Head 1st Person (Cam2 OK)", "Masquer tête 1ère pers. (Camera2)", "一人称で頭非表示 (Cam2表示)", "Kopf 1st-P aus (Cam2 an)", "Ocultar cabeza 1ªP (Cam2)", "1인칭 머리 숨김 (Cam2 표시)"),
            ["Afficher dans le menu"] = new Entry("Show in Menu", "Afficher dans le menu", "メニューで表示", "Im Menü anzeigen", "Mostrar en menú", "메뉴에서 표시"),
            ["Miroir 3D dans le menu principal"] = new Entry("Keep 3D Mirror in Main Menu", "Miroir 3D dans le menu principal", "メイン画面に3D鏡を残す", "3D-Spiegel im Hauptmenü", "Espejo 3D en menú", "메인 메뉴 3D 거울 유지"),
            ["Luminosité shader Toon"] = new Entry("Toon Shader Brightness", "Luminosité shader Toon", "Toon明るさ", "Toon-Helligkeit", "Brillo shader Toon", "툰 셰이더 밝기"),
            ["Bloom Beat Saber"] = new Entry("Beat Saber Bloom", "Bloom Beat Saber", "Beat Saber ブルーム", "Beat Saber Bloom", "Bloom Beat Saber", "Beat Saber 블룸"),

            // --- Quick Tab (GameplaySetup / BSMLSettings) ---
            ["VRC2BeatSaber — Accès Rapide"] = new Entry("VRC2BeatSaber — Quick Access", "VRC2BeatSaber — Accès Rapide", "VRC2BeatSaber — クイック設定", "VRC2BeatSaber — Schnellzugriff", "VRC2BeatSaber — Acceso Rápido", "VRC2BeatSaber — 빠른 설정"),
            ["Recharger"] = new Entry("Reload", "Recharger", "更新", "Neu laden", "Recargar", "새로고침"),
            ["Masquer tête en 1ère pers."] = new Entry("Hide Head in 1st Person", "Masquer tête en 1ère pers.", "一人称で頭を非表示", "Kopf in 1st-Person aus", "Ocultar cabeza 1ª pers.", "1인칭 머리 숨김"),

            // --- Dynamic runtime strings ---
            ["menu_tooltip"] = new Entry(
                "Open VRC2BeatSaber settings (Avatars, T-Pose Calibration, LipSync, PhysBones, Wings, AudioLink)",
                "Ouvrir l'interface VRC2BeatSaber (Avatars, Calibration T-Pose, LipSync, PhysBones, Ailes, AudioLink)",
                "VRC2BeatSaber 設定を開く (アバター、Tポーズ調整、リップシンク、PhysBones、翼、AudioLink)",
                "VRC2BeatSaber-Menü öffnen (Avatare, Kalibrierung, LipSync, PhysBones, Flügel, AudioLink)",
                "Abrir menú VRC2BeatSaber (Avatares, Calibración, LipSync, PhysBones, Alas, AudioLink)",
                "VRC2BeatSaber 설정 열기 (아바타, 보정, 립싱크, PhysBones, 날개, AudioLink)"),
            ["cal_default_hint"] = new Entry(
                "Stand straight in T-Pose (head centered between arms) then press Calibrate.",
                "Debout en T-Pose (tête au milieu des bras) puis appuie sur Calibrer.",
                "まっすぐ立ちTポーズ（両腕の中央に頭）で調整ボタンを押してください。",
                "Gerade in T-Pose stehen (Kopf mittig) und Kalibrieren drücken.",
                "Ponte recto en T-Pose (cabeza centrada) y pulsa Calibrar.",
                "바르게 서서 T포즈(양팔 중앙에 머리)를 취하고 보정 버튼을 누르세요."),
            ["cal_countdown"] = new Entry(
                "T-Pose (stand straight, arms wide, head centered): {0}s...",
                "T-Pose (debout, bras écartés, tête au milieu) : {0}s...",
                "Tポーズ（まっすぐ立ち両腕を広げて）: あと {0}秒...",
                "T-Pose (gerade stehen, Arme ausbreiten): {0}s...",
                "T-Pose (recto, brazos extendidos): {0}s...",
                "T포즈 (바르게 서서 양팔 벌리기): {0}초..."),
            ["cal_lost_both"] = new Entry("left and right sabers", "des sabres gauche et droit", "左右のセイバー", "linken und rechten Saber", "los sables izquierdo y derecho", "왼쪽 및 오른쪽 세이버"),
            ["cal_lost_left"] = new Entry("left saber", "du sabre gauche", "左セイバー", "linken Saber", "el sable izquierdo", "왼쪽 세이버"),
            ["cal_lost_right"] = new Entry("right saber", "du sabre droit", "右セイバー", "rechten Saber", "el sable derecho", "오른쪽 세이버"),
            ["cal_lost_error"] = new Entry(
                "Calibration error: tracking of {0} was lost during calibration.",
                "Erreur dans la calibration : le tracking {0} a été perdu pendant la calibration.",
                "調整エラー: 計測中に{0}のトラッキングが失われました。",
                "Kalibrierungsfehler: Tracking vom {0} verloren.",
                "Error de calibración: se perdió el tracking de {0}.",
                "보정 오류: 보정 중 {0}의 트래킹이 끊겼습니다."),
            ["cal_ok"] = new Entry(
                "T-Pose OK! Height {0:F2}m ({1:F2}x) | Arms {2:F2}x | Auto floor",
                "OK T-Pose ! Taille {0:F2}m ({1:F2}x) | Bras {2:F2}x | Sol auto",
                "Tポーズ完了！身長 {0:F2}m ({1:F2}x) | 腕 {2:F2}x | 床自動",
                "T-Pose OK! Größe {0:F2}m ({1:F2}x) | Arme {2:F2}x | Auto-Boden",
                "¡T-Pose OK! Altura {0:F2}m ({1:F2}x) | Brazos {2:F2}x | Suelo auto",
                "T포즈 완료! 키 {0:F2}m ({1:F2}x) | 팔 {2:F2}x | 바닥 자동"),
            ["cal_spread_error"] = new Entry(
                "Calibration error: stretch both arms out in T-Pose (sabers visible).",
                "Erreur dans la calibration : écarte bien les deux bras en T-Pose.",
                "調整エラー: 両腕をTポーズに広げてください。",
                "Kalibrierungsfehler: Beide Arme weit in T-Pose ausstrecken.",
                "Error de calibración: extiende bien ambos brazos en T-Pose.",
                "보정 오류: 양팔을 T포즈로 넓게 펼쳐 주세요."),
            ["cal_reset"] = new Entry(
                "Calibration reset (auto floor enabled).",
                "Calibration réinitialisée (sol auto actif).",
                "キャリブレーションをリセットしました（床自動オン）。",
                "Kalibrierung zurückgesetzt (Auto-Boden aktiv).",
                "Calibración restablecida (suelo automático activo).",
                "보정이 초기화되었습니다 (바닥 자동 활성화)."),
            ["no_avatar"] = new Entry("No avatar loaded.", "Aucun avatar chargé.", "アバター未読み込み", "Kein Avatar geladen.", "Ningún avatar cargado.", "로드된 아바타 없음."),
            ["audiolink_test_start"] = new Entry("Test AudioLink (Menu)", "Test AudioLink (Menu)", "AudioLink テスト", "AudioLink testen", "Probar AudioLink", "AudioLink 테스트"),
            ["audiolink_test_stop"] = new Entry("Stop AudioLink Test", "Arrêter test AudioLink", "AudioLink 停止", "Test stoppen", "Detener prueba", "테스트 중지"),
            ["cal_live_fmt"] = new Entry(
                "HMD {0:F2}m | Arms {1:F2}m | Scale {2:F2}x | ArmScale {3:F2}x",
                "HMD {0:F2}m | Bras {1:F2}m | Taille {2:F2}x | Bras {3:F2}x",
                "HMD {0:F2}m | 腕幅 {1:F2}m | 身長 {2:F2}x | 腕 {3:F2}x",
                "HMD {0:F2}m | Arme {1:F2}m | Größe {2:F2}x | Arme {3:F2}x",
                "HMD {0:F2}m | Brazos {1:F2}m | Escala {2:F2}x | Brazos {3:F2}x",
                "HMD {0:F2}m | 팔폭 {1:F2}m | 키 {2:F2}x | 팔 {3:F2}x"),
            ["quick_countdown"] = new Entry(
                "4s countdown: stand straight in T-Pose (head centered)!",
                "Compte à rebours 4s : debout en T-Pose (tête au milieu) !",
                "4秒カウントダウン：まっすぐ立ちTポーズしてください！",
                "4s Countdown: Gerade in T-Pose stehen!",
                "Cuenta atrás 4s: ¡ponte recto en T-Pose!",
                "4초 카운트다운: 바르게 서서 T포즈를 취하세요!"),
            ["avatars_found_fmt"] = new Entry(
                "{0} avatar(s) in VrcAvatars",
                "{0} avatar(s) dans VrcAvatars",
                "VrcAvatars に {0} 件のアバター",
                "{0} Avatar(e) in VrcAvatars",
                "{0} avatar(es) en VrcAvatars",
                "VrcAvatars에 아바타 {0}개"),
            ["no_avatar_hint"] = new Entry(
                "Place your .vrcbs files in <Beat Saber>\\VrcAvatars\\",
                "Place tes fichiers .vrcbs dans <Beat Saber>\\VrcAvatars\\",
                ".vrcbs ファイルを <Beat Saber>\\VrcAvatars\\ に配置",
                ".vrcbs-Dateien in <Beat Saber>\\VrcAvatars\\ ablegen",
                "Coloca tus .vrcbs en <Beat Saber>\\VrcAvatars\\",
                ".vrcbs 파일을 <Beat Saber>\\VrcAvatars\\ 에 넣으세요")
        };
    }
}
