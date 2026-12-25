# BeatVoiceChat (Période de Test)

> [!WARNING]
> **PÉRIODE DE TEST (Pre-release)** : Mod add-on autonome de chat vocal multijoueur pour Beat Saber.

**BeatVoiceChat** est un mod indépendant à rajouter par-dessus votre installation multijoueur (`BeatTogether` + `MultiplayerCore`, avec ou sans `BeatSaberPlus`).  
Il suffit de l'installer pour que toutes les personnes disposant du mod puissent se parler en lobby et en partie. Les joueurs qui n'ont pas `BeatVoiceChat` peuvent toujours jouer avec vous normalement (sans crash ni déconnexion).

## Fonctionnalités
- **Plug & Play sans serveur externe** : utilise le réseau `MultiplayerCore` (`MpPacketSerializer` + `SendUnreliable`) avec compression audio µ-law 16 kHz.
- **Périphériques & Micro** (**Mod Settings → Beat Voice Chat**) :
  - Choix du microphone d'entrée
  - **Mute micro** rapide
  - Mode **Détection vocale (VAD)** avec seuil réglable ou **Push-to-Talk** (touche `V` / bouton `Y` manette gauche)
  - **Gain micro** (20 % – 300 %) et **Volume global réception** (0 % – 200 %)
- **Contrôle par joueur** (onglet **Voice Chat** directement dans le lobby multijoueur) :
  - **Slider de volume individuel** (0 % – 200 %) pour chaque joueur
  - **Bouton Mute / Unmute** par personne + **Mute tous les joueurs**
  - Indicateur en direct de qui parle (`[PARLE]` / `[MUTE]` / `%`)

## Installation (BSManager — Glisser-Déposer)
1. Téléchargez le `.zip` correspondant à votre version de Beat Saber dans **[Releases](https://github.com/Vortex85190/BeatVoiceChat/releases)** :
   - `BeatVoiceChat-BS1.47.0.zip` (Beat Saber 1.47.0)
   - `BeatVoiceChat-BS1.40.8.zip` (Beat Saber 1.40.8)
2. Glissez-déposez le `.zip` directement sur la fenêtre de **BSManager**.

### Dépendances requises
- `BSIPA`
- `SiraUtil`
- `BeatSaberMarkupLanguage` (BSML)
- `MultiplayerCore` (et `BeatTogether` pour les serveurs communautaires)

## Compiler pour toutes vos instances BSManager
Exécutez `.\BuildAllVersions.ps1` : le script détecte automatiquement toutes les instances dans `D:\BSManager\BSInstances` disposant de `MultiplayerCore`, compile la DLL adaptée à chaque version et génère les archives `.zip` prêtes pour BSManager.

## Licence
Sous licence **MIT** — voir [LICENSE](./LICENSE).
