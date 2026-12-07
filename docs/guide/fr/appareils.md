# Appareils

🇬🇧 [English version](../en/devices.md) · [← Sommaire](index.md)

La page **Appareils** regroupe tout ce qui se connecte à ShiftBridge : manettes Zwift et autres télécommandes Bluetooth, capteur cardio, clavier et manettes de jeu.

![Page Appareils](../images/fr/devices.png)

## Manettes Zwift (Play, Click, Click v2, Ride)

1. Fermez Zwift et déconnectez la manette de votre téléphone et de votre trainer : **une manette n'accepte qu'une connexion à la fois**.
2. **Rechercher les manettes**, puis appuyez sur un bouton de la manette pour la réveiller.
3. **Connecter**.

Chaque manette connectée affiche sa batterie, son signal et son firmware. Le bouton **⋯ (Plus d'actions)** propose :

- **Renommer…** : un nom à vous (laissez vide pour retrouver le nom d'origine) ;
- **Faire vibrer** : pour savoir quelle manette est laquelle ;
- **Oublier cette manette** : elle ne se reconnectera plus toute seule.

La recherche s'arrête d'elle-même quand toutes les manettes connues sont connectées. Relancez **Rechercher les manettes** pour en ajouter une.

### Click v2 et Ride v2 verrouillées

Depuis le firmware 1.3, ces manettes se **verrouillent** environ une minute après la connexion si Zwift ne les a pas « déverrouillées » dans les dernières 24 h. Sur la Click v2, seule la manette **gauche** est concernée. Choisissez comment ShiftBridge s'en occupe dans **Appareils → Avancé → Click v2 : verrou de la manette gauche** :

- **Redémarrer la manette gauche chaque minute** (par défaut, expérimental) : ShiftBridge la redémarre avant que le verrou ne tombe. Elle est indisponible quelques secondes à chaque fois ; la droite reste utilisable.
- **Manette droite seule** : la gauche n'est pas connectée. Dans le profil par défaut, le bouton **B** de la droite passe la vitesse inférieure.
- **Déverrouiller avec l'appli Zwift** : ShiftBridge signale seulement le verrou.

Pour déverrouiller avec Zwift (valable aussi pour la Ride v2, qui n'a pas les deux premiers modes) :

1. ouvrez l'application Zwift et connectez-y la manette 10 à 30 secondes ;
2. fermez **complètement** Zwift ;
3. revenez dans ShiftBridge.

### Vibration

La manette dont vous appuyez le bouton vibre à chaque changement de vitesse (deux fois quand vous êtes en butée), et toutes vibrent quand l'application le demande. Pour la couper : **Avancé → Vibration des manettes**.

Toujours dans **Avancé** : **Reconnexion automatique des manettes**.

## Cardio

Une ceinture ou une montre cardio Bluetooth (en **mode diffusion**) peut être republiée vers votre application, avec le trainer « ShiftBridge Trainer » : puissance, cadence, vitesse et fréquence cardiaque arrivent alors par un seul appareil.

1. Déconnectez d'abord la ceinture de votre téléphone ou de votre montre (beaucoup n'acceptent qu'une ou deux connexions).
2. Carte **Cardio** → **Rechercher en Bluetooth**, choisissez le capteur, **Connecter**.

Le dernier capteur est reconnecté au lancement. Connecter ou retirer un capteur redémarre le proxy du trainer : votre application se reconnecte toute seule. La fréquence cardiaque n'est republiée que si le [virtual shifting](trainer.md) est actif.

## Télécommandes et groupes Bluetooth (bêta)

Ces appareils sont reconnus par **Rechercher les manettes** puis **Connecter**, comme une manette Zwift. Leurs boutons apparaissent ensuite dans la page **Touches** avec des assignations par défaut (haut = vitesse +, bas = vitesse −). Ils ne vibrent pas.

| Appareil | Remarques |
|---|---|
| Thinkrider VS200, CYCPLUS BC2 et T7H, Magene Onelap Key | Télécommandes de guidon |
| Elite Square, Wheeltop EDS | Boutons du trainer ou de la commande |
| Wahoo KICKR Bike, Stages SB20 | Restent aussi proposés comme trainers ; leurs boutons se connectent ici en parallèle |
| Stages SB200 et autres appareils OpenBikeControl (bêta) | Reconnus à leur service OpenBikeControl ; chaque bouton garde sa fonction par défaut et peut être réassigné. Le SB200 reste aussi proposé comme trainer |
| **Shimano Di2** (D-Fly) | Affectez d'abord les palettes à des canaux D-Fly dans l'appli **E-Tube** de Shimano (EW-WU111 ou dérailleur arrière sans fil). Les canaux apparaissent dans Touches (appui court, long, double). La Di2 passe aussi ses vraies vitesses. |
| **SRAM AXS / eTap** | Mode simple, sans appairage : « Levier (gauche ou droit) : un appui » et « … : deux appuis rapprochés ». Gauche et droite ne sont pas distingués, et le dérailleur passe aussi sa vitesse. |
| **L-TWOO eRX / eR9** | Saisissez d'abord le **code PIN** à trois caractères du groupe dans **Avancé**. Un code faux est signalé dans le journal. |

> Ces protocoles viennent de projets publics et **n'ont pas été éprouvés sur du vrai matériel**. Si un appareil n'est pas reconnu ou se comporte mal, utilisez l'[inspecteur Bluetooth](depannage.md#inspecteur-bluetooth).

### SRAM AXS : mode avancé (expérimental)

Dans **Avancé → SRAM AXS : mode avancé**, ShiftBridge s'appaire au dérailleur, lit son pignon et en déduit le sens de chaque changement. La page Touches propose alors « Pignon plus petit » (levier droit en général) et « Pignon plus grand » (levier gauche en général).

1. Cochez le mode et connectez le dérailleur.
2. Maintenez le bouton AXS du dérailleur jusqu'au clignotement.
3. Cliquez sur **Appairer**.

⚠️ **L'appairage change la clé du dérailleur : l'appli SRAM devra s'y reconnecter.** Si les leviers ont été inversés dans l'appli SRAM, les libellés le sont aussi. Rien n'est envoyé quand le dérailleur est déjà en bout de cassette. La clé est enregistrée dans `config.json` : ne partagez pas ce fichier (l'[export des réglages](reglages.md#sauvegarde-des-réglages) l'exclut).

## Clavier, télécommandes et manettes de jeu (Windows)

Carte **Clavier et manettes de jeu** :

- **Utiliser le clavier et les télécommandes (HID)** : clavier, télécommande de présentation ou multimédia, boutons Bluetooth de guidon qui se présentent comme un clavier.
  - **Avaler les touches assignées** : une touche assignée n'atteint plus l'application au premier plan (ni Zwift, ni le navigateur…). Préférez des touches inutilisées ailleurs : F13 à F24, touches média.
  - Certaines touches multimédia (volume, lecture) agissent quand même sur Windows.
- **Utiliser les manettes de jeu (Xbox, joysticks)** : manettes Xbox (vibration comprise), Switch Pro Controller en Bluetooth et joysticks HID, lus même quand une autre fenêtre a le focus. Une manette de jeu ne peut pas être masquée : si l'application d'entraînement la lit aussi, désactivez-la dans ses réglages pour éviter un double déclenchement.

Ensuite, page **Touches → Ajouter une touche** : voir [Touches](touches.md#ajouter-une-touche-clavier-télécommande-manette-de-jeu).

### Ma télécommande Bluetooth n'apparaît pas dans la recherche

C'est normal : une télécommande multimédia ou de présentation est un **clavier Bluetooth (HID)**, que Windows garde pour lui. Appairez-la dans les **paramètres Bluetooth de Windows** (le lien *Ouvrir les paramètres Bluetooth* est dans l'encadré *Manette introuvable ?*), cochez **Utiliser le clavier et les télécommandes (HID)**, puis assignez ses boutons dans **Touches**.

Le clavier et les manettes de jeu ne sont pas disponibles sur Android et macOS pour l'instant.
