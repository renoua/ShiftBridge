# ShiftBridge sur macOS

🇬🇧 [English version](../en/macos.md) · [← Sommaire](index.md)

ShiftBridge fonctionne sur les Mac **Apple Silicon et Intel** sous **macOS 13** ou plus récent (une seule application universelle). Cette version est une contribution de Donald Munro.

Installation : voir [Installation](installation.md#macos).

## Autorisations

- **Bluetooth** : autorisez-le quand macOS le demande. Sinon : **Réglages Système → Confidentialité et sécurité → Bluetooth**, cochez ShiftBridge, puis relancez l'application.
- **Réseau local** : autorisez-le aussi, pour que les applications d'entraînement trouvent ShiftBridge. Le lien **Réglages du réseau local** de la page Application y mène.

Relancez ShiftBridge après avoir changé une autorisation refusée.

## Connexion aux applications

Sur Mac, les applications d'entraînement se connectent par **Wi-Fi / réseau local** (OpenBikeControl) ou **DirCon**. ShiftBridge s'annonce sur le réseau (Bonjour) et affiche ses adresses IP et ports dans la page **Application**, pour les applications qui demandent une adresse manuelle.

Manettes, trainers et capteurs cardio se connectent en Bluetooth, comme sous Windows.

## En arrière-plan

ShiftBridge peut tourner fenêtre fermée. Son icône dans la **barre des menus** affiche la vitesse ; son menu change de vitesse (+, −, centrale), active ou arrête le virtual shifting, affiche ou verrouille la superposition, rouvre la fenêtre et quitte.

Dans **Réglages** :

- **Affichage** : la superposition de la vitesse, au-dessus du jeu. Glissez-la pour la déplacer, molette pour la redimensionner ; verrouillée, elle laisse passer les clics.
- **Démarrage** : *Ouvrir ShiftBridge à l'ouverture de session*, *Fermer la fenêtre la cache*, *Démarrer sans afficher la fenêtre*.

## Pas encore disponible sur Mac

- La sortie **Bluetooth** vers l'application (utilisez le réseau).
- Le clavier, les télécommandes HID et les manettes de jeu.

Compilation et distribution (développeurs) : voir [docs/macos.md](../../macos.md) (en anglais).
