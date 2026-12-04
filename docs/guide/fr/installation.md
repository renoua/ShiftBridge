# Installation et mises à jour

🇬🇧 [English version](../en/installation.md) · [← Sommaire](index.md)

Tous les fichiers se téléchargent depuis la page des [**versions (Releases)**](https://github.com/renoua/ShiftBridge/releases) du projet, dans la section *Assets* de la version la plus récente.

| Système | Fichier | Configuration requise |
|---|---|---|
| Windows | `ShiftBridge.exe` | Windows 10 (version 2004) ou plus récent, Bluetooth Low Energy |
| Android | `ShiftBridge-X.Y.Z.apk` | Android 7.0 ou plus récent |
| macOS | `ShiftBridge-macos.dmg` | macOS 13 ou plus récent, Mac Apple Silicon ou Intel |

## Windows

1. Téléchargez `ShiftBridge.exe` et rangez-le dans un dossier à vous (par exemple `Documents\ShiftBridge`). **Il n'y a rien à installer** : c'est un fichier unique.
2. Double-cliquez dessus. Si Windows affiche « Windows a protégé votre ordinateur » (SmartScreen), cliquez sur **Informations complémentaires** puis **Exécuter quand même** : l'exécutable n'est pas signé par un éditeur payant.
3. Au premier lancement, Windows peut demander d'autoriser ShiftBridge sur le **réseau privé** (pare-feu) : acceptez, sinon votre application d'entraînement ne le trouvera pas en Wi-Fi.
4. L'[assistant de démarrage](demarrage-rapide.md) s'ouvre.

Une seule copie de ShiftBridge peut tourner à la fois : si vous le relancez, un message indique qu'il est déjà ouvert (regardez dans la barre des tâches ou la zone de notification).

Vos réglages sont enregistrés dans `%APPDATA%\ShiftBridge\config.json`. Pour désinstaller, supprimez l'exe et ce dossier.

## Android

- Téléchargez l'APK depuis les Releases, ouvrez-le et autorisez l'installation depuis cette source si Android le demande.
- Au premier lancement, acceptez les autorisations **Appareils à proximité** (Bluetooth) et **Notifications**. Voir la page [Android](android.md) pour le reste.

## macOS

1. Ouvrez `ShiftBridge-macos.dmg` et glissez ShiftBridge dans **Applications**.
2. L'application n'est pas notariée par Apple : au premier lancement, faites un **clic droit → Ouvrir**. Sous macOS 15 et plus, si ce choix n'apparaît pas, ouvrez **Réglages Système → Confidentialité et sécurité** et cliquez sur **Ouvrir quand même** à côté du message concernant ShiftBridge.
3. Autorisez le **Bluetooth** et l'accès au **réseau local** quand macOS les demande. Voir la page [macOS](macos.md).

## Mises à jour

**Windows.** Au lancement puis toutes les 24 h, ShiftBridge vérifie s'il existe une version plus récente. Si oui, un bandeau apparaît sur l'Accueil :

- **Mettre à jour** télécharge le nouvel exe, vérifie son empreinte SHA-256, le remplace et redémarre ShiftBridge. Si le virtual shifting est actif, une confirmation est demandée (les manettes se déconnectent quelques secondes).
- **Notes de version** ouvre la page de la version sur GitHub.
- Si le dossier de l'exe n'est pas modifiable (par exemple `C:\Program Files`), le bouton ouvre la page de téléchargement pour un remplacement à la main.

Dans **Réglages → Mises à jour** :

- *Rechercher les mises à jour automatiquement* : décochez pour ne plus rien vérifier. La vérification est une requête anonyme vers github.com (votre adresse IP et la version de l'application, rien d'autre).
- *Recevoir aussi les versions de test* : propose aussi les préversions, publiées pour essai avant tout le monde. Elles apportent les nouveautés plus tôt mais peuvent contenir des défauts.
- *Rechercher maintenant* lance une vérification immédiate.

**Android.** Installez le nouvel APK par-dessus l'ancien (vos réglages sont conservés), ou laissez le Play Store faire si vous l'avez installé de là.

**macOS.** ShiftBridge signale les nouvelles versions ; téléchargez le nouveau `.dmg` depuis le lien proposé dans **Réglages** et remplacez l'application.
