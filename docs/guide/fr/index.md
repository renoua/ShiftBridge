# Guide d'utilisation de ShiftBridge

🇬🇧 [English version](../en/index.md) · [← Retour au projet](https://github.com/renoua/ShiftBridge)

ShiftBridge permet d'utiliser vos manettes **Zwift Play, Click, Click v2 et Ride** (et d'autres télécommandes Bluetooth, un clavier ou une manette de jeu) dans d'autres applications d'entraînement que Zwift : TrainingPeaks Virtual, Les jeux du cycle et toute appli compatible [OpenBikeControl](https://openbikecontrol.org). Il peut aussi ajouter des **vitesses virtuelles** à votre home trainer.

ShiftBridge est gratuit et libre (GPL-3.0). Il fonctionne sous **Windows**, **Android** et **macOS**.

![Accueil de ShiftBridge](../images/fr/home.png)

## Comment ça marche

ShiftBridge se place entre vos manettes et votre application d'entraînement, et, si vous le voulez, entre votre trainer et cette application :

```
Manettes Zwift, télécommandes, clavier ──▶ ShiftBridge ──▶ Application d'entraînement
                                               │  ▲
                        Home trainer ◀─────────┘  └── « ShiftBridge Trainer »
```

- **Sans trainer** : chaque appui est traduit en action (vitesse + / −, navigation…) et envoyé à l'application. C'est elle qui applique ses propres vitesses virtuelles.
- **Avec trainer** : ShiftBridge se connecte à votre trainer et le republie sous le nom **« ShiftBridge Trainer »**. Il applique lui-même les vitesses virtuelles, même si l'application n'en propose pas.

> **Zwift n'est pas concerné.** Zwift n'implémente pas OpenBikeControl : pour rouler sur Zwift, appairez vos manettes directement dans Zwift, sans ShiftBridge.

## Sommaire

1. [Installation et mises à jour](installation.md)
2. [Démarrage rapide](demarrage-rapide.md) : de zéro à votre première sortie
3. [Appareils](appareils.md) : manettes Zwift, cardio, télécommandes et groupes Bluetooth, clavier et manettes de jeu
4. [Touches](touches.md) : choisir l'action de chaque bouton, profils par application, mode test
5. [Trainer et vitesses virtuelles](trainer.md)
6. [Connexion à votre application](applications.md) : Bluetooth, Wi-Fi / réseau local, DirCon
7. [Réglages](reglages.md) : superposition, démarrage, langue, unités, sauvegarde
8. [Android](android.md)
9. [macOS](macos.md)
10. [Dépannage et signaler un problème](depannage.md)

## À savoir

- ShiftBridge est un **projet indépendant**, non affilié à Zwift, Inc. Le protocole des manettes vient de rétro-ingénierie publique et peut changer avec les mises à jour de firmware.
- C'est une **bêta** : il a été essayé sur un nombre limité de manettes, de trainers et d'applications. Les retours sont bienvenus, voir [Dépannage](depannage.md#signaler-un-problème).
- ShiftBridge **ne collecte aucune donnée** : voir la [politique de confidentialité](../../../PRIVACY.md).
