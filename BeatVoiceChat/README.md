<a id="top"></a>

# BeatVoiceChat — Multiplayer Voice Chat Add-on (Test Release)

<div align="center">

### 🌍 Choose your language / Choisis ta langue / 言語を選択 / Sprache wählen / Elige tu idioma / 언어 선택

[**🇬🇧 English**](#lang-en) &nbsp;|&nbsp;
[**🇫🇷 Français**](#lang-fr) &nbsp;|&nbsp;
[**🇯🇵 日本語**](#lang-ja) &nbsp;|&nbsp;
[**🇩🇪 Deutsch**](#lang-de) &nbsp;|&nbsp;
[**🇪🇸 Español**](#lang-es) &nbsp;|&nbsp;
[**🇰🇷 한국어**](#lang-ko)

<sub>Standalone multiplayer voice chat add-on for <b>Beat Saber 1.29.1, 1.34.2, 1.37.0, 1.39.1, 1.40.8, 1.42.0, 1.44.1 & 1.47.0</b> (MIT License — Pre-release / Test Period).<br/>Works with <b>BeatTogether</b> + <b>MultiplayerCore</b> (with or without BeatSaberPlus). No external server required.</sub>

</div>

---

<a id="lang-en"></a>
## 🇬🇧 English — Complete Guide

> [!WARNING]
> **TEST PERIOD (Pre-release):** Please report any bugs or audio issues via [GitHub Issues](https://github.com/Vortex85190/BeatVoiceChat/issues).

### How It Works
- **Plug & Play over MultiplayerCore:** Encodes microphone audio into lightweight 16 kHz µ-law frames and sends them via `MpPacketSerializer` (`SendUnreliable`) inside your multiplayer lobby.
- **100% Compatible with Standard BeatTogether:** Players who do **not** have `BeatVoiceChat` installed can still join and play with you normally (their client safely ignores unknown voice packets). Everyone who has `BeatVoiceChat` installed can talk and hear each other.

### What You Need
- **[BSManager](https://github.com/Zagrios/bs-manager)** (recommended) on **Beat Saber `1.29.1`, `1.34.2`, `1.37.0`, `1.39.1`, `1.40.8`, `1.42.0`, `1.44.1`, or `1.47.0`**.
- Required dependencies: **BSIPA**, **SiraUtil**, **BeatSaberMarkupLanguage (BSML)**, **MultiplayerCore** (and **BeatTogether** for community servers — `.zip`s are also included in the release).

### Step 1 — Install via BSManager (Drag & Drop)
1. Go to [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1).
2. Download the `.zip` matching your Beat Saber version (`BeatVoiceChat-BS1.29.1.zip` through `BeatVoiceChat-BS1.47.0.zip`).
3. Open **BSManager**, select your Beat Saber instance, and **drag & drop the `.zip` directly onto the BSManager window**.

### Step 2 — Configure Devices & Per-Player Controls
- **Devices & Mic (`Mod Settings → Beat Voice Chat`):**
  - Choose your **Microphone** input device, toggle **Mute Mic**, switch between **Voice Activity (VAD)** and **Push-to-Talk** (`V` key / Left Controller `Y` button), adjust **VAD Threshold**, **Mic Gain** (`20%–300%`), and **Master Voice Volume** (`0%–200%`).
- **Per-Player Controls (Multiplayer Lobby → `Voice Chat` tab):**
  - Pick any connected player from the dropdown, adjust their **individual volume (`0%–200%`)**, **Mute / Unmute** them individually, or **Mute All**.

---

<a id="lang-fr"></a>
## 🇫🇷 Français — Guide Complet

> [!WARNING]
> **PÉRIODE DE TEST (Pre-release) :** Merci de signaler tout bug ou souci audio dans les [Issues GitHub](https://github.com/Vortex85190/BeatVoiceChat/issues).

### Comment ça marche
- **Plug & Play via MultiplayerCore :** Encode l'audio du micro en µ-law 16 kHz léger et l'envoie via `MpPacketSerializer` (`SendUnreliable`) directement dans votre lobby multijoueur, sans serveur externe.
- **100 % compatible BeatTogether d'origine :** Les joueurs qui n'ont **pas** `BeatVoiceChat` peuvent quand même se connecter et jouer avec vous normalement (leurs clients ignorent simplement les paquets audio). Tous ceux qui ont `BeatVoiceChat` s'entendent et se parlent.

### Prérequis
- **[BSManager](https://github.com/Zagrios/bs-manager)** sur **Beat Saber `1.29.1`, `1.34.2`, `1.37.0`, `1.39.1`, `1.40.8`, `1.42.0`, `1.44.1` ou `1.47.0`**.
- Dépendances : **BSIPA**, **SiraUtil**, **BeatSaberMarkupLanguage (BSML)**, **MultiplayerCore** (et **BeatTogether** pour les serveurs communautaires — les `.zip` sont aussi fournis dans la release).

### Étape 1 — Installation avec BSManager (Glisser-Déposer)
1. Allez dans [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1).
2. Téléchargez le `.zip` correspondant à votre version (`BeatVoiceChat-BS1.29.1.zip` jusqu'à `BeatVoiceChat-BS1.47.0.zip`).
3. Ouvrez **BSManager** et **glissez-déposez directement le `.zip` sur la fenêtre de BSManager**.

### Étape 2 — Réglages Périphériques & Par Joueur
- **Micro & Périphériques (`Mod Settings → Beat Voice Chat`) :**
  - Choix du **Microphone**, **Mute micro**, **Détection vocale (VAD)** avec seuil réglable ou **Push-to-Talk** (touche `V` / bouton `Y` manette gauche), **Gain micro** (`20%–300%`), **Volume global** (`0%–200%`).
- **Par joueur (dans le Lobby Multijoueur → onglet `Voice Chat`) :**
  - Sélectionnez n'importe quel joueur connecté pour régler son **volume individuel (`0%–200%`)**, le **Mute / Unmute**, ou **Mute tous les joueurs**.

---

<a id="lang-ja"></a>
## 🇯🇵 日本語 — ガイド

- **概要:** `MultiplayerCore` 経由で外部サーバー不要のマルチプレイボイスチャットを追加します（16 kHz µ-law 圧縮）。`BeatVoiceChat` 未導入のプレイヤーとも通常通りプレイ可能です。
- **導入手順:**
  1. [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1) からバージョンに合った `.zip`（`BeatVoiceChat-BS1.47.0.zip` または `BeatVoiceChat-BS1.40.8.zip`）をダウンロード。
  2. **BSManager** のウィンドウに `.zip` をドラッグ＆ドロップしてインストール（必須：`BSIPA`, `SiraUtil`, `BSML`, `MultiplayerCore`）。
- **設定:** `Mod Settings → Beat Voice Chat` でマイク選択・VAD/Push-to-Talk（`V`キー / 左 `Y`ボタン）・ゲイン調整が可能。ロビーの `Voice Chat` タブでプレイヤーごとの音量（0%–200%）やミュートを設定できます。

---

<a id="lang-de"></a>
## 🇩🇪 Deutsch — Anleitung

- **Funktionsweise:** Eigenständiges Voice-Chat-Add-on über `MultiplayerCore` (16 kHz µ-law, kein externer Server nötig). Spieler ohne `BeatVoiceChat` können problemlos mitspielen.
- **Installation:**
  1. Passende `.zip`-Datei unter [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1) herunterladen (`1.47.0` oder `1.40.8`).
  2. Direkt per **Drag & Drop in BSManager** ziehen (benötigt `BSIPA`, `SiraUtil`, `BSML`, `MultiplayerCore`).
- **Einstellungen:** Unter `Mod Settings → Beat Voice Chat` (Mikrofon, VAD / Push-to-Talk `V` / `Y`, Gain) und im Multiplayer-Lobby-Tab `Voice Chat` (Lautstärke 0%–200% & Mute pro Spieler).

---

<a id="lang-es"></a>
## 🇪🇸 Español — Guía

- **Cómo funciona:** Add-on de chat de voz multijugador vía `MultiplayerCore` (16 kHz µ-law, sin servidor externo). Los jugadores sin el mod pueden jugar contigo sin problemas.
- **Instalación:**
  1. Descarga el `.zip` de tu versión en [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1) (`1.47.0` o `1.40.8`).
  2. **Arrastra y suelta el `.zip` en BSManager** (requiere `BSIPA`, `SiraUtil`, `BSML`, `MultiplayerCore`).
- **Ajustes:** En `Mod Settings → Beat Voice Chat` (micrófono, VAD / Push-to-Talk `V` / `Y`, ganancia) y en la pestaña `Voice Chat` del lobby (volumen individual 0%–200% y silenciar por jugador).

---

<a id="lang-ko"></a>
## 🇰🇷 한국어 — 가이드

- **작동 방식:** `MultiplayerCore`를 통해 외부 서버 없이 멀티플레이 음성 채팅을 제공합니다(16 kHz µ-law). 모드가 없는 플레이어와도 정상적으로 함께 플레이할 수 있습니다.
- **설치 방법:**
  1. [**Releases**](https://github.com/Vortex85190/BeatVoiceChat/releases/tag/v1.0.0-test.1)에서 버전에 맞는 `.zip` 다운로드 (`1.47.0` 또는 `1.40.8`).
  2. **BSManager** 창에 `.zip` 파일을 드래그 앤 드롭 (필수: `BSIPA`, `SiraUtil`, `BSML`, `MultiplayerCore`).
- **설정:** `Mod Settings → Beat Voice Chat`에서 마이크/VAD/Push-to-Talk(`V` 키 / 왼쪽 `Y` 버튼) 설정, 로비의 `Voice Chat` 탭에서 플레이어별 볼륨(0%–200%) 및 음소거 가능.

---

## License
MIT License — see [LICENSE](./LICENSE).
