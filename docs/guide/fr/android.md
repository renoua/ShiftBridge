# ShiftBridge sur Android

🇬🇧 [English version](../en/android.md) · [← Sommaire](index.md)

La version Android fonctionne comme celle de Windows : mêmes manettes, mêmes touches, même virtual shifting, mêmes pages (Accueil, Appareils, Touches, Trainer, **Appli**, Réglages). Elle demande Android 7.0 ou plus récent.

## Premier lancement

- Autorisez **Appareils à proximité** (Bluetooth) : sans cette autorisation, aucune manette ne peut être trouvée. Si vous l'avez refusée, un bandeau de l'Accueil l'indique et ouvre les réglages de l'application.
- Autorisez les **notifications** : la notification garde ShiftBridge actif pendant la séance.
- Jusqu'à Android 11, la **localisation** doit être activée pour trouver des appareils Bluetooth (exigence d'Android).

## Où tourne votre application d'entraînement ?

| Application d'entraînement | Connexion à utiliser |
|---|---|
| **Sur le même téléphone ou la même tablette** | Onglet **Appli** → **Wi-Fi / réseau local**, puis dans l'application choisissez OpenBikeControl à l'adresse `127.0.0.1` (adresse et port affichés dans l'onglet). Le Bluetooth ne sert pas dans ce cas. |
| **Sur un autre appareil** (PC, Apple TV…) | **Bluetooth** si votre téléphone sait s'annoncer (sinon l'option l'indique), ou **Wi-Fi / réseau local** / DirCon. |

En Bluetooth, l'application voit le **nom Bluetooth du téléphone**, pas « ShiftBridge ».

## Garder ShiftBridge actif

- Un **service de premier plan** garde le pont actif écran éteint ou quand l'application d'entraînement est devant. Sa notification affiche la vitesse virtuelle et l'état des manettes, et propose **Vitesse +**, **Vitesse −** et **Quitter**.
- Certains fabricants (Samsung, Xiaomi…) tuent les applications en arrière-plan : le bouton **Garder ShiftBridge actif (réglages de la batterie)** de l'Accueil ouvre les réglages pour exclure ShiftBridge de l'optimisation de la batterie.
- Si Android a quand même arrêté ShiftBridge, une notification propose de le rouvrir.

## Différences avec Windows

- Pas de superposition par-dessus l'application : la **notification** la remplace.
- Clavier, télécommandes HID et manettes de jeu ne sont pas encore pris en charge.
- Pour changer de langue : quittez ShiftBridge depuis sa notification, puis rouvrez-le.
