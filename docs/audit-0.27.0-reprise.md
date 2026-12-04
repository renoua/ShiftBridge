# Audit 0.27.0 : où en est-on, ce qu'il reste

Point de reprise de l'audit 0.27.0 (plan initial : `C:\Users\Antoine\.claude\plans\audite-l-application-pour-transient-leaf-of-d17fccb8-7054-4a3e-b965-cf7db56ea72c.md`).

**Décisions prises**
- Une seule version **0.27.0**.
- Nouveautés retenues : diagnostic complet, testeur de touches, macOS en arrière-plan, unités impériales, réglages du trainer par appli, Mac Intel.
- **Mise à jour Windows : aucun changement** (SHA-256 de GitHub, comme avant).
- Hors périmètre : thème clair, mise à jour de l'APK hors Play Store, clavier et manettes de jeu sur Android et macOS. Le journal reste en français.

## État au moment de l'arrêt

| Vérification | Résultat |
|---|---|
| `dotnet test ShiftBridge.sln` | **721 tests au vert** (707 avant, 14 nouveaux dans `tests/ShiftBridge.Core.Tests/Audit027Tests.cs`) |
| Solution Windows | compile, 0 avertissement |
| Vues Avalonia (`src/ShiftBridge.Desktop`) | compilent |
| APK Android (Debug) | compile |
| Hôte macOS | non compilé : seulement par la CI |

- **Rien n'est commité.** Environ 70 fichiers sont modifiés ou ajoutés dans l'arbre de travail.
- Ne pas commiter `message.txt` ni `message3.txt` (journaux de l'utilisateur).
- La version n'a pas encore été changée (toujours 0.26.0).

---

## 1. Fait (code, sans interface sauf mention)

### Lot A : stabilité du cœur
- **A1, reconnexion du trainer** (`ReconnectingTrainerLink`) :
  - un abonnement n'est mémorisé qu'une fois accepté ;
  - à la reconnexion, chaque abonnement est restauré séparément : un refus isolé est journalisé ; c'est l'échec si aucun n'est rétabli, ou si la liaison retombe.
- **A2, manette arrêtée** : `IController.IsRunning` ajouté.
  - `BridgeService.Connect` et `SetAutoReconnect(true)` relancent une manette dont la boucle est arrêtée.
  - La fin de boucle lève `InfoChanged`, ce qui rafraîchit la liste.
- **Bug trouvé en route, ligne d'appareil figée** : `DeviceRowViewModel` fige désormais l'état, la batterie, le micrologiciel, `IsRunning`, `CanPair`, `CanVibrate` et `IsBusy` à sa création. Avant, `ShowsSameAs` comparait des valeurs lues en direct sur la même manette : l'état ne se mettait plus à jour à l'écran.
- **A3, canal natif Zwift** (`ZwiftTrainerChannel`) :
  - indicateur `_mayHoldGear` : `ReleaseAsync` envoie le rapport 0 même après un échec ;
  - `OnNativeFailed` du proxy tente ce rapport 0.
- **A4** : vitesse affichée mise à l'échelle seulement si `ProxyShifts`.
- **A5** : verrou dans `Start`/`Stop` de `ControllerScanner`, `BleTrainerScanner` et `BleHeartRateScanner`.
- **A6** : `_proxyRestarting` ; les vitesses restent à ShiftBridge pendant la republication cardio.
- **A7** :
  - coupure pendant la restauration détectée (`OnDropped` sur la nouvelle liaison) ;
  - `DirConClient._alive` (fin de la boucle de lecture) ;
  - boucle de lecture DirCon sur un jeton propre (A13).
- **A8, rapport renvoyé à l'appli** : oublié quand plus aucune appli n'est connectée, et renvoyé à l'arrivée d'un client (`ClientsChanged`).
- **A9** : gestionnaires des transports protégés (`BridgeService.Guarded`).
- **A10** : `_disconnected` capturé dans le minuteur de verrouillage du Click v2.
- **A11** : poignée de main native via `WaitAsync`, 2 essais à la réouverture.
- **A12** : jetons de liaison libérés (`BleButtonController`, `SramAxsAdvancedController` avec `LinkToken()`), ancien `_cts` libéré dans `Start`.
- **A14** : vitesse centrale par défaut, `VirtualGearState(count, 0)`.
- **A15** : mesure du braquet refusée en mode natif (`Err_MeasureNative`).
- **A16, configuration tolérante** :
  - `TolerantEnumConverter.HandleNull` ;
  - `KnownDevices` purgé des entrées nulles ou vides, `SramAxsKeys` des valeurs vides.
- **A17** :
  - `ObcTcpServer.SetBattery` pousse la batterie aussitôt ;
  - `TrainerDiscovery` apparie l'adresse IP arrivée dans une réponse séparée (et la demande) ;
  - `FtmsCodec.ScaleSpeed` met aussi la vitesse moyenne à l'échelle ;
  - indicateurs volatils (`Enabled`, `NativeZwiftMode`, `IsActive`, `_firstSampleLogged`).
- **Écartés après examen :**
  - enregistrer le trainer seulement après une connexion réussie : garder le choix de l'utilisateur est voulu ;
  - calculer l'ajustement du point de contrôle hors du verrou de l'arbitre : c'est sûr tel quel.

### Lot B : plateformes
- **B1, sortie Bluetooth vers l'appli** :
  - `RestartBleTransportAsync` est appelé par `OnBluetoothTurnedOn` ;
  - statut « En attente du Bluetooth » au lieu de « non disponible » (`_bleUnavailableText`) ;
  - Windows relance l'annonce interrompue (`ScheduleReadvertise`, 2 s → 30 s).
- **B2** : état du Bluetooth Android suivi par `AppRuntime`, avec le contexte de l'application (et non plus par l'activité).
- **B3/B4, nouveau `AndroidBleScanner`** :
  - récepteur Bluetooth et écran ;
  - écran éteint : scan filtré par les adresses connues (`IKnownDevicesScanner`, alimenté par `BridgeService.PushKnownDevicesToScanner`) et par l'identifiant constructeur Zwift ;
  - relance toutes les 25 min ;
  - `Stopped` toujours levé hors du verrou ;
  - `BleAdvertisementHub.EnsureRunning()` est appelé par `StartScan`.
- **B5** : try/catch sur les rappels des fils Binder et CoreBluetooth (`AndroidBleConnection`, serveur GATT Android, `MacBleConnection`, `BleTrainerLink`).
- **B6, liaison GATT Android** : découverte sérialisée (`_discoverGate`), accès par `Gatt` qui lève `IOException` si la liaison est libérée.
- **B7** : notification « Rouvrir ShiftBridge » si Android refuse la relance « sticky ».
- **B8** : bandeau « localisation désactivée » sous Android 6 à 11 (`BridgePermissions`).
- **B9/B10, réseau** :
  - `MdnsAdvertiser` réannonce quand le réseau change ;
  - carte réseau choisie sans exiger d'adresse MAC ;
  - identité DirCon aléatoire mémorisée (`Obc/LocalIdentity.cs`, fichier `device-id`) quand la MAC est masquée.
- **B11** : au plus 4 clients par serveur TCP (`TcpAccept.MaxClients`).
- **B12, Android** : verrou Wi-Fi à faible latence, wake lock renouvelé toutes les 30 min, sans comptage de références.
- **B14, Windows** :
  - une seconde instance ramène la fenêtre (EventWaitHandle `Local\ShiftBridge.Activate`, `MainWindow.BringToFront`) ;
  - icône de notification libérée ;
  - anciens gestionnaires du périphérique ignorés.
- **B15** : `data_extraction_rules.xml` (aucun transfert d'appareil à appareil).
- **B16** : attente bornée du fil principal pour Bonjour (macOS, non compilé ici).
- **Non faits (choix)** :
  - `autoConnect: true` sous Android : trop risqué sans matériel ;
  - annonce Android en mode équilibré ;
  - nettoyage du cache d'export Android.

### Lot C : performances
- **C1** : journal mis en file et versé en une fois (`EnqueueLog`/`DrainLog`), heure de l'événement conservée.
- **C2** : `BleAddress.ToText` sans LINQ ; `FtmsCodec.BaseUuid` sans chaîne.
- **C3** : trame Zwift identique à la précédente ignorée (`_lastButtonFrame`, remis à zéro par `ReleaseAllButtons`).
- **C4** : `InputAggregator.Replace` sans allocation si rien ne change ; tampon `WM_INPUT` réutilisé (`RawHidJoysticks`).
- **Non fait** : allocations de `WinBleScanner`.

### Nouveautés : ViewModel et moteur faits, interface à faire
- **E5, réglages du trainer par appli** :
  - `TrainerOverrides` dans `Profile.Trainer` ;
  - `BridgeService` : `ApplyEffectiveTrainerSettings`, `AppHandlesShifting` (appliqué), `AppHandlesShiftingSetting`, `TrainerSettingsProfileName`, `GetProfileTrainer`/`SetProfileTrainer` ;
  - les setters de la page Trainer écrivent dans le profil actif s'il remplace le réglage ;
  - ViewModel : `MainViewModel.ProfileTrainer.cs`.
- **E2, testeur de touches** : `BridgeService.TestMode` et `ActionsTriggered` ; `ButtonRowViewModel.TriggeredText` ; `MainViewModel.Tester.cs`. Le mode test se coupe en quittant la page.
- **E4, unités** : `Core/Localization/UnitFormat.cs`, `AppConfig.Units`, `MainViewModel.Units.cs`.
  - Poids saisis dans l'unité affichée.
  - Vitesse de la superposition convertie.
  - `GearRatioText` affiche le développement ou les gear inches.
- **E1, diagnostic** :
  - `Presentation/CrashLog.cs`, commun et branché sous Windows, Android (`MainApplication`) et macOS (`Program.cs`) ;
  - `Presentation/DiagnosticReport.cs` ;
  - `MainViewModel.Support.cs` : `CopyDiagnosticReportCommand`, `SaveLogCommand` (.txt sur les 3 hôtes), `ReportStatus`, liste `Problems` et `ShowTrainerChecklist` (60 s sans appli) ;
  - proxy : `CompatibilityReport`.
- **Lot D, ViewModel déjà fait :**
  - D1 : le proxy démarre en quittant l'étape Trainer ; `ControllerLink*` et `TrainerLink*`.
  - D3 : `KnownZwiftModels` et `SyncZwiftRows` ; décompte des touches de l'Accueil.
  - D4 : `ShowNextStepBanner` ; relancer l'assistant réaffiche le bandeau.
  - D5 : `ActionItem.ToString`.
  - D6 : `_busyDevices` et `DeviceRowViewModel.IsBusy`/`IsIdle` ; commandes concurrentes.
  - D7 : l'éditeur suit le profil actif ; `ProfileMismatchText`.
  - D8 :
    - résultat de l'appairage AXS (`DeviceMessage`) ;
    - boutons de test grisés sans appli et passant par `_bridge.Shift` ;
    - `RestartNowCommand` et `CanRestartForLanguage`.
  - D9 : nom et attributs mDNS du trainer Wi-Fi mémorisés (`TrainerWifiName`, `TrainerTxt`).
  - D10 : `Connecter` cardio selon le capteur choisi ; « Choisir un trainer » (`Proxy_ChooseTrainer`).
  - D20 : icône de notification toujours présente (`MainWindow.SyncTray`).
  - D22 : temporisations annulées à l'arrêt (`_lifetimeCts`…).

---

## 2. Reste à faire

### 2.1 Tests à écrire (avant tout le reste)
- `AppProfileTests` (E5) :
  - réglages effectifs à la connexion et au départ d'une appli ;
  - `SetGearCount`, `SetDrivetrain` et `SetAppHandlesShiftingAsync` écrivent dans le profil actif s'il remplace le réglage.
- `ButtonTesterTests` (E2) : en mode test, aucun envoi ni changement de vitesse ; relâchement toujours envoyé ; `ActionsTriggered` levé.
- `UnitFormatTests` (E4) : vitesse, conversion kg/lb, gear inches, `Normalize`.
- `DiagnosticReportTests` (E1) : sections présentes ; aucune clé SRAM.
- `ConfigExportTests` : aller-retour de `Profile.Trainer` ; `TrainerOverrides.Normalized()` ; `KnownZwiftModels` normalisé.
- `LocalizationTests` : les paires `_One`/`_Many` diffèrent en français (après D12).
- **À nettoyer :** `BridgeService.SendTestActionAsync` n'est plus utilisé par l'interface ; le retirer s'il ne sert pas aux tests.

### 2.2 Interfaces : propriétés du ViewModel à brancher (WPF `src/ShiftBridge.App/Views`, Android `src/ShiftBridge.Android/Views`, Avalonia `src/ShiftBridge.Desktop/Views`)

**Touches**
- Case `ButtonTestMode` (`Buttons_TestMode`, info-bulle `Buttons_TestModeTip`) et bandeau `Buttons_TestModeOn` quand elle est cochée.
- Par ligne : `TriggeredText` visible si `HasTriggeredText`.
- Avertissement `ProfileMismatchText` (si `HasProfileMismatch`).
- Section « Trainer pour cette appli », visible si `IsEditingAppProfile` :
  - case `ProfileTrainerEnabled` (`Profile_TrainerOwn`, `Profile_TrainerOwnTip`) ;
  - curseur `ProfileGearCountValue` (8 à 24) avec `ProfileGearCountText` ;
  - `ProfileChainringText`, `ProfileCogText` et `ProfileDrivetrainError` ;
  - `ProfileAppHandlesShifting` ;
  - libellés `Trainer_GearCount`, `Trainer_Chainring`, `Trainer_Cog`, `Trainer_AppShifts`.

**Trainer**
- `TrainerSettingsNotice`.
- Carte `ShowTrainerChecklist` (`Checklist_Title`, `Checklist_1` à `Checklist_3`).
- Libellés des poids liés à `RiderWeightLabel` et `BikeWeightLabel`, à la place de `x:Static Trainer_RiderWeight`/`Trainer_BikeWeight`.
- Barre de progression indéterminée pendant `IsMeasuring`.

**Accueil**
- Liste `Problems` (si `HasProblems`, titre `Problems_Title`) : `Text`, et un bouton `ActionText` → `Action` avec `CommandParameter="{Binding Parameter}"` si `HasAction`.

**Assistant, étape Appli**
- Deux badges `ControllerLinkState`/`ControllerLinkText` et `TrainerLinkState`/`TrainerLinkText`, à la place du seul `AppState`.
- Bouton de recherche : libellé « Rechercher les manettes » (D13).

**Appareils**
- `DeviceMessage`.
- Boutons de ligne avec `IsEnabled="{Binding IsIdle}"`.

**Réglages**
- Sélecteur `UnitOptions`/`SelectedUnitOption` (`Units_Label`, `Units_Tip`).
- Case `ShowNextStepBanner` (`Settings_ShowNextStep`).
- Bouton `RestartNowCommand` (`Lang_RestartNow`) visible si `CanRestartForLanguage`.
- Windows : revoir le texte `App_MinimizeToTray`. L'icône est désormais toujours là ; la case ne règle plus que la réduction.

**Diagnostic**
- Boutons `CopyDiagnosticReportCommand` (`Report_Copy`, info-bulle `Report_CopyTip`) et `SaveLogCommand` (`Report_Save`), avec `ReportStatus`.

### 2.3 Lot D restant
- **D2, Windows** : boîte de saisie au thème sombre (`WpfHost.PromptTextAsync`, Background `Bg`, Foreground `Text`, barre de titre sombre) ; `ConfirmAsync(message, label)` en fenêtre du thème avec un bouton nommant l'action.
- **D2, macOS** : bouton par défaut « Annuler » pour les confirmations (`MacAppHost.ShowDialogAsync`).
- **D11** : la carte « À vérifier » (voir Trainer ci-dessus).
- **D12, pluriels français** : `Ble_Found_*`, `Wifi_Found_*`, `Trainer_Reconnects_*` ; `Inspect_Tree`, `Inspect_Listening` (« (s) »).
- **D13, vocabulaire** :
  - `Action_GoToGear` → « Aller à la vitesse… », `Buttons_GearTargetTip` → « Vitesse visée » ;
  - « Rechercher les manettes » dans l'assistant ;
  - `Onb_DoneBody` : « Appli » → « Application » ;
  - `Devices_LocalIntro` : « onglet » → « page » ;
  - `Step_1` « sur 3 » → « sur 5 » ;
  - « Poids du cycliste » partout ; genre de « superposition » ; apostrophes des chaînes `Mac_*`.
- **D14, messages d'erreur** :
  - `Err_NoPeripheralRole*` doivent nommer « Wi-Fi / réseau local » ;
  - `Wifi_NoneFound` → « section Avancé ci-dessous », qui s'ouvre d'elle-même ;
  - code PIN L-TWOO faux affiché sur la ligne de l'appareil ;
  - `Trainer_ConnectFailed` et `Hr_ConnectFailed` traduits en messages `Err_*` actionnables.
- **D15, jargon** :
  - `Main_Subtitle` ;
  - libellé des trainers Bluetooth (`BleTrainerScanner.cs:15-28`) : barres de signal et capacités en clair ;
  - `"FTMS"` en dur dans `MainViewModel.Overlay.cs` (`UpdateOverlay`) → nouvelle chaîne ;
  - ports dans la section Avancé.
- **D16** : afficher le nom du profil par défaut traduit (aujourd'hui « Défaut (type Zwift) » est écrit dans la configuration).
- **D17, Android Diagnostic** : journal hors de la ScrollView, défilement vers la fin.
- **D18, Android** : `FlexLayout` avec retour à la ligne (`DevicesView.xaml:72`, `TrainerView.xaml:146`), liste des actions en largeur souple, onglets avec retour à la ligne.
- **D19, Android, accessibilité** :
  - `CollapsibleSection` (description de l'en-tête et état ouvert ou fermé) ;
  - onglets : rôle et état « sélectionné » ;
  - `InfoButton` annoncé comme un bouton ;
  - `UserAppTheme = Dark`.
- **D20, Windows** : `MinHeight` 520 (`MainWindow.xaml`) ; ordre de tabulation de `ButtonsView.xaml` ; détails d'un appareil atteignables au clavier.
- **D21, macOS** :
  - pastilles avec symbole et nom accessible ; ambre distinct (`UiStateBrushConverter`) ;
  - menu ⋯ pour « Oublier » ;
  - aides Trainer, cardio et Mises à jour ;
  - libellé « Wi-Fi / réseau local ».

### 2.4 E3 : macOS en arrière-plan (compilable seulement par la CI)
- `MacAppHost.SupportsTray => true`.
- `TrayIcon` d'Avalonia dans `MacApp.axaml.cs` : vitesse + / − / centrale, virtual shifting, superposition, Ouvrir, Quitter.
- La croix cache la fenêtre (réglage).
- Ouverture à la session par `ServiceManagement.SMAppService.MainApp`.
- `Desktop/GearOverlayWindow.axaml` : Topmost, sans bordure, transparente, liée à `OverlayGear`, `OverlaySegments`, `OverlayDetail`, `OverlayTelemetry`. Une fois verrouillée : `NSWindow.IgnoresMouseEvents` via le handle de la plateforme.
- **B13** : `NSProcessInfo.ProcessInfo.BeginActivity(UserInitiated | LatencyCritical, …)` tant que le pont tourne.
- Section « Démarrage » dans `Desktop/Views/SettingsView.axaml`.

### 2.5 E6 : Mac Intel
- `ShiftBridge.MacOS.csproj` : `RuntimeIdentifiers` = `osx-arm64;osx-x64` (retirer `RuntimeIdentifier`).
- `.github/workflows/macos.yml` :
  - chemin du `.app` universel, à vérifier dans le journal de la CI ;
  - DMG `ShiftBridge-macos.dmg`, aussi téléversé sous `ShiftBridge-macos-arm64.dmg` pour les clients 0.26.
- `MacReleaseChecker.AssetName` : nouveau nom, sinon l'ancien.
- `docs/macos.md` et les README : Apple Silicon et Intel ; macOS 15 : Réglages → Confidentialité et sécurité → « Ouvrir quand même ».

### 2.6 Fin
- README FR et EN : tableau « État du projet (v0.27.0) », nombre de tests, nouveautés.
- Version **0.27.0** :
  - `ShiftBridge.App.csproj` ;
  - `ShiftBridge.Android.csproj` (`Version`, `ApplicationDisplayVersion`, `ApplicationVersion` **2700**) ;
  - `ShiftBridge.MacOS.csproj` (`Version`, `ApplicationVersion` 2700).
- Publication (voir la mémoire « always publish ») :
  - `publish-0.27.0/ShiftBridge.exe` et `publish-0.27.0/ShiftBridge-0.27.0.apk` ;
  - commit, push, release GitHub ;
  - demander préversion de test ou version stable (plutôt test : beaucoup de Bluetooth).

---

## 3. Vérification
- `rtk dotnet test ShiftBridge.sln` doit rester au vert.
- **Compilation :**
  - `dotnet build src/ShiftBridge.Desktop` ;
  - Android : `dotnet build src/ShiftBridge.Android/ShiftBridge.Android.csproj -f net10.0-android -p:AndroidSdkDirectory=H:\Simlink\Android\Sdk -p:JavaSdkDirectory="G:\Program Files\Eclipse Adoptium\jdk-17.0.21.9-hotspot"`, depuis PowerShell.
- **Contrôle à l'écran sous Windows** (UI Automation et captures) : sauvegarder d'abord `%APPDATA%\ShiftBridge\config.json`, puis le restaurer.
- **Sur le matériel :**
  - Bluetooth éteint puis rallumé, et veille : la sortie Bluetooth revient seule ;
  - coupure du trainer : il revient ;
  - Android écran éteint : une manette réveillée est retrouvée ;
  - SRAM AXS, Click v2 ;
  - réglages par appli avec TPV.

## 4. Pièges rencontrés
- Dans Git Bash, de longs heredocs (`<<'EOF'`) contenant du C# ont échoué (« unexpected EOF »). Écrire le contenu dans un fichier, ou utiliser `python - <<'PYEOF'`.
- Certains fichiers sont en CRLF, d'autres en LF : faire les remplacements en préservant les fins de ligne. Python sous Windows convertit en CRLF si le fichier n'est pas ouvert en binaire.
- Android : `Environment` est ambigu (`System`/`Android.OS`) ; l'énumération du verrou Wi-Fi est `global::Android.Net.WifiMode`.
