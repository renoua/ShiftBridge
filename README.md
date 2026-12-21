# ShiftBridge

🇬🇧 [Read in English](README.en.md)

Utilisez vos manettes **Zwift Play, Click, Click v2 et Ride** dans d'autres applications d'entraînement (TrainingPeaks Virtual, Les jeux du cycle…) grâce au protocole ouvert [OpenBikeControl](https://openbikecontrol.org). Gratuit, licence GPL-3.0, un seul `.exe` Windows sans installation, une version **Android** et une version **macOS**.

> Projet indépendant, non affilié à Zwift, Inc. Le protocole des manettes est issu de rétro-ingénierie publique et peut changer avec leurs mises à jour de firmware.

## 📖 Guide d'utilisation

**Toute la documentation utilisateur est dans le [guide d'utilisation](docs/guide/fr/index.md)** : installation, démarrage rapide, appareils, touches, trainer, connexion aux applications, réglages, Android, macOS et dépannage.

## Principe

```
Manettes Zwift, télécommandes, clavier ──▶ ShiftBridge ──▶ appli d'entraînement
                                               │  ▲
                        Home trainer ◀─────────┘  └── « ShiftBridge Trainer »
```

ShiftBridge traduit chaque appui en action (vitesse +/−, navigation…) et l'envoie à l'appli d'entraînement par OpenBikeControl. S'il est relié à votre trainer, il le republie sous le nom « ShiftBridge Trainer » et applique lui-même les vitesses virtuelles ; sinon, c'est l'appli qui les gère.

**Zwift lui-même n'implémente pas OpenBikeControl** : pour jouer sur Zwift, appairez vos manettes directement à Zwift, sans ShiftBridge.

## Téléchargement

Dernière version sur la page des [Releases](https://github.com/renoua/ShiftBridge/releases) : `ShiftBridge.exe` (Windows 10 ou plus, sans installation), `ShiftBridge-X.Y.Z.apk` (Android 7.0 ou plus), `ShiftBridge-macos.dmg` (macOS 13 ou plus, Apple Silicon et Intel). Voir [Installation et mises à jour](docs/guide/fr/installation.md).

## En bref

1. Page **Appareils** → *Rechercher les manettes* → *Connecter* (fermez d'abord Zwift : une manette n'accepte qu'une connexion).
2. Page **Touches** : vérifiez ou changez l'action de chaque bouton.
3. Page **Trainer** (facultatif) : choisissez votre trainer, puis *Activer le virtual shifting*.
4. Page **Application** : laissez *Wi-Fi / réseau local* activé ; dans votre appli, choisissez « ShiftBridge » comme manette et « ShiftBridge Trainer » comme trainer.

Un assistant de démarrage fait tout cela au premier lancement. En cas de problème : [Dépannage](docs/guide/fr/depannage.md).

## État du projet (v0.32.0)

> **Testé avec un matériel limité.** ShiftBridge a été essayé par son auteur sur un petit nombre de manettes, d'appareils et d'applications. D'autres modèles, trainers, firmwares ou applications peuvent se comporter différemment : considérez-le comme une **bêta**. Les retours sont bienvenus (page *Réglages* → journal de diagnostic, puis une [issue GitHub](https://github.com/renoua/ShiftBridge/issues)). Dans le tableau, « à valider sur matériel réel » signifie « pas encore confirmé sur un éventail large de matériel ».

| Fonction | État |
|---|---|
| Analyse des trames Play / Click / Ride, mapping, vitesse virtuelle, répétition sur appui long, cycle de vie (déconnexion, arrêt, clients bloqués, configuration) | Testé (866 tests automatisés, trames construites à la main) |
| Langue de l'interface : français si le système est en français (fr-FR, fr-BE, fr-CH, fr-CA…), anglais sinon ; sélecteur Automatique / Français / English dans les options avancées (pris en compte au redémarrage). Les textes sont dans `src/ShiftBridge.Core/Localization/Strings.resx` (anglais) et `Strings.fr.resx` (français). Le journal Diagnostic reste en français | Testé (cohérence des ressources, choix de la langue, rendu des libellés) ; **rendu à l'écran non vérifié** (Windows et Android) |
| Clavier, télécommandes HID, manettes Xbox et joysticks (Windows) : identité de touche ouverte, fusion multi-périphériques, mapping XInput/HID, chaîne jusqu'à l'OBC | Testé avec un faux fournisseur d'entrées |
| Manette Nintendo Switch Pro Controller en Bluetooth (rapport complet 0x30, décodage vérifié sur des rapports réels) | Testé sur matériel réel : boutons, croix, sticks, L/R, ZL/ZR |
| Clavier (hook global, avalage des touches), manettes Xbox (XInput), autres joysticks HID | Compile ; **pas encore exercé avec du matériel réel** |
| Refonte de l'interface (0.15 : cinq pages Accueil / Appareils / Touches / Trainer / Application + Réglages, cardio dans Appareils, sections « Avancé » repliables par page, retour d'un clic) | Windows : **vérifiée à l'écran** (capture de chaque page, largeur minimale comprise) ; Android : compile (Debug), **rendu à vérifier sur un téléphone** |
| Autres éléments d'interface (superposition enrichie, bandeau de permission Android, icône de notification) | Compile ; **pas encore exercés à l'écran** : à vérifier visuellement |
| OBC réseau (mDNS + TCP) et DirCon | Testé avec des clients simulés ; **pas encore avec de vraies applications** |
| Connexion BLE aux manettes, vibration, OBC Bluetooth | Écrit, **à valider sur matériel réel** |
| Télécommandes et groupes BLE (VS200, BC2, T7H, Onelap Key, Di2, AXS simple, KICKR Bike, Elite Square, SB20, SB200 et appareils OpenBikeControl, Wheeltop, L-TWOO) et inspecteur Bluetooth (0.19) | Décodeurs et cycle de vie testés avec des trames publiées et un faux BLE ; **jamais essayés avec le vrai matériel** |
| Cardio : décodage 0x2A37, recherche, source avec reconnexion, service 0x180D republié par le proxy (lecture locale, écriture refusée), redémarrage du proxy au changement de capteur | Testé avec de faux capteurs et un faux trainer ; **pas encore avec une vraie ceinture, ni avec TPV / Les jeux du cycle** (qu'une appli accepte la FC d'un trainer DirCon est à valider) |
| Trainers Tacx sans FTMS (NEO Smart T2800, Neo 2T…) : pilotés en **FE-C sur Bluetooth** et vus par l'appli comme un trainer **FTMS** (service de synthèse : commandes et mesures traduites). Le virtual shifting réécrit la pente des pages 0x33, ou passe par le mode natif Zwift si le trainer le propose. Le canal FE-C reste relayé. Un trainer sans FTMS ni FE-C est signalé « non pilotable » (les vitesses repartent alors vers l'appli). Le rapport de compatibilité liste aussi les services non relayés | Codec validé sur les trames réelles d'un NEO T2800 ; proxy testé avec un faux trainer ; **à valider avec TPV sur matériel réel** |
| Palettes analogiques Play / Ride (0.31) : seuil de déclenchement réglable par modèle (page Appareils → Avancé), jauges en direct, hystérésis contre les rafales | Logique testée ; **pas encore essayé avec une vraie manette** ; seuil Ride par défaut à valider |
| Click v2 : codes `0x0A`/`0x0B`, sens des champs du Click v1, seuil des palettes | Hypothèses à confirmer avec le mode Diagnostic |
| Android : l'APK se compile (Debug et Release) et le manifeste est vérifié ; l'abstraction Bluetooth est couverte par des tests avec une fausse plateforme | Testé côté logique |
| Android : scan, connexion GATT des manettes et du trainer, OBC Bluetooth périphérique, service de premier plan, mDNS sous Android | Écrit, **jamais exécuté sur un appareil** : à valider sur matériel réel (le Bluetooth ne fonctionne pas dans l'émulateur) |
| Zone de notification (Windows) : info-bulle avec la vitesse, menu vitesse + / − / centrale, virtual shifting, affichage et verrouillage de la superposition | Implémenté ; menu **non encore exercé à l'écran** |
| Assistant de démarrage (0.26) et sauvegarde des réglages (export / import) | Windows : assistant vérifié à l'écran ; export / import testés (aller-retour, clés SRAM exclues, fichiers invalides) ; Android et macOS : compilent (macOS : vues communes), **rendu à vérifier** |
| Nouveautés 0.27 : rapport de diagnostic à copier et journal à enregistrer, testeur de touches (rien n'est envoyé à l'appli), unités impériales, réglages du trainer propres à chaque appli, liste « À régler » de l'Accueil avec la marche à suivre, boîtes de dialogue au thème sombre (Windows) | Logique testée (rapport, unités, réglages par appli, testeur) ; Windows et Android : compilent, **rendu à vérifier** |
| macOS en arrière-plan (0.27) : icône de la barre des menus avec la vitesse, superposition, ouverture à la session, fermeture qui cache la fenêtre ; application universelle Apple Silicon et Intel | Compilé par la CI seulement ; **à vérifier sur un Mac** (Intel compris) |
| Nouveautés 0.29 : coupure du trainer signalée partout (« Trainer injoignable » avec un conseil et **Relancer**), journal sans répétitions pendant une coupure, carte « Compatibilité du trainer », ligne « Séance » sur l'Accueil, alerte de batterie faible, refus d'un autre ShiftBridge pris pour une manette | Logique testée ; Windows : coupure et reconnexion **vérifiées à l'écran avec un faux trainer** ; **à valider avec un vrai trainer** ; Android : compile, rendu à vérifier ; macOS : CI seulement |
| Assistant Click v2, chiffrement Play | Non implémenté |

## Publier une release (mainteneurs)

Pour publier : créer la release GitHub avec le fichier **`ShiftBridge.exe`** (ce nom exact) et un tag `vX.Y.Z`. Les brouillons sont ignorés. **Versions de test** : publiez la release en *préversion* (`gh release create … --prerelease`, tag toujours numérique `vX.Y.Z`) ; seuls les utilisateurs qui ont coché **Réglages → Mises à jour → Recevoir aussi les versions de test** se la voient proposer, les autres restent sur la dernière version stable. Une fois validée, passez-la en version stable (`gh release edit vX.Y.Z --prerelease=false --latest`) pour la proposer à tous. Pour tester sans publier : `SHIFTBRIDGE_UPDATE_FEED=http://localhost:8000/latest.json` remplace l'adresse de l'API.

## Compiler

```
dotnet test ShiftBridge.sln
dotnet publish src/ShiftBridge.App/ShiftBridge.App.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

Prérequis : SDK .NET 10, Windows 10 (build 19041) ou plus. Les tests tournent aussi sous Linux et macOS.

### Android

Prérequis supplémentaires : le workload `maui-android`, un JDK 17 et le SDK Android (plateforme 36).

```
dotnet workload install maui-android
dotnet publish src/ShiftBridge.Android/ShiftBridge.Android.csproj -f net10.0-android -c Release -o apk
```

Si le SDK Android n'est pas détecté, ajoutez `-p:AndroidSdkDirectory=<chemin du SDK>` (et `-p:JavaSdkDirectory=<chemin du JDK 17>`). L'APK `apk/com.antoinerenou.shiftbridge-Signed.apk` est signé avec une clé de debug ; pour une diffusion, fournissez votre propre clé (`-p:AndroidKeyStore=true -p:AndroidSigningKeyStore=… -p:AndroidSigningKeyAlias=…`). Les projets Android sont dans `ShiftBridge.Android.sln`, à part de `ShiftBridge.sln`, pour que la version Windows se compile sans le workload.

## Structure

- `src/ShiftBridge.Core` : protocoles et logique pure (testable sans Bluetooth).
- `src/ShiftBridge.Platform` : orchestrateur `BridgeService`, serveurs TCP/mDNS/DirCon, et la logique Bluetooth indépendante de la plateforme (`Ble/Abstractions` : scan, liaison GATT, annonce).
- `src/ShiftBridge.Platform.Windows` : Bluetooth WinRT.
- `src/ShiftBridge.Platform.Android` : Bluetooth Android (`BluetoothGatt`, `BluetoothGattServer`).
- `src/ShiftBridge.Presentation` : `MainViewModel`, partagé par les deux interfaces.
- `src/ShiftBridge.App` : interface WPF (Windows).
- `src/ShiftBridge.Android` : interface .NET MAUI et service de premier plan (Android).

Sources et attributions : voir [NOTICE.md](NOTICE.md).

## Confidentialité

ShiftBridge ne collecte aucune donnée et n'envoie rien à son développeur : voir la [politique de confidentialité](PRIVACY.md) ([version web](https://renoua.github.io/ShiftBridge/privacy.html)).

## Licence

Copyright (C) 2025-2026 Antoine Renou. ShiftBridge est un logiciel libre distribué sous licence [GNU GPL v3](LICENSE) : sans aucune garantie.
