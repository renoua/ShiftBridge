# Démarrage rapide

🇬🇧 [English version](../en/quick-start.md) · [← Sommaire](index.md)

Ce chemin vous mène de l'installation à votre première sortie. Comptez cinq minutes.

## Avant de commencer

- **Une manette n'accepte qu'une connexion à la fois.** Fermez Zwift, déconnectez la manette de votre téléphone et de votre trainer, puis éteignez-la et rallumez-la.
- **Un trainer Bluetooth n'accepte en général qu'un seul contrôleur.** Fermez l'appli du fabricant (Wahoo, Tacx, Elite…) sur votre téléphone, et n'appairez pas le trainer dans les paramètres Bluetooth de Windows.
- Le PC (ou le téléphone) et l'appareil qui fait tourner l'application d'entraînement doivent être sur le **même réseau Wi-Fi** si vous utilisez la connexion réseau.

## L'assistant de démarrage

Au premier lancement, un assistant vous guide en trois étapes : **manettes**, **trainer**, **application**. Chaque étape peut être passée et faite plus tard. Vous pouvez le relancer à tout moment depuis **Réglages → Outils → Relancer l'assistant de démarrage**, ou avec le bouton **Assistant** de l'Accueil.

![Assistant : vos manettes](../images/fr/onboarding-2.png)

## Les quatre étapes

### 1. Connecter les manettes

Page **Appareils** → **Rechercher les manettes**. Appuyez sur un bouton de chaque manette pour la réveiller : elle apparaît dans la liste, puis **Connecter**. ShiftBridge s'en souvient et la reconnecte tout seul aux lancements suivants.

Détails et problèmes de connexion : [Appareils](appareils.md).

### 2. Vérifier les touches

Page **Touches** : les manettes Zwift ont déjà des **assignations par défaut** (vitesse + / −, navigation…). Appuyez sur un bouton : son voyant s'allume. Changez l'action d'un bouton avec la liste déroulante à côté.

Détails : [Touches](touches.md).

### 3. Choisir votre trainer (facultatif mais recommandé)

Page **Trainer** : choisissez **Wi-Fi / Ethernet** ou **Bluetooth**, lancez la recherche, sélectionnez votre trainer puis **Activer le virtual shifting**. ShiftBridge le republie sous le nom **« ShiftBridge Trainer »** et applique lui-même les vitesses virtuelles.

Sans trainer, ShiftBridge envoie seulement les appuis à l'application, qui gère alors ses propres vitesses.

Détails : [Trainer et vitesses virtuelles](trainer.md).

### 4. Relier votre application d'entraînement

Page **Application** : laissez **Wi-Fi / réseau local** activé (le plus simple), ou activez **Bluetooth**. Puis, dans votre application d'entraînement :

- comme **trainer**, choisissez **« ShiftBridge Trainer »** (et non votre trainer sous son propre nom) ;
- comme **manette / contrôleur**, choisissez **« ShiftBridge »** (en Bluetooth, le nom affiché est celui de votre PC, voir [Connexion à votre application](applications.md)) ;
- **désactivez le virtual shifting de l'application** si ShiftBridge s'en charge, pour éviter le double emploi.

La dernière étape de l'assistant montre deux voyants qui passent au vert dès que l'application utilise la manette et le trainer :

![Assistant : votre application d'entraînement](../images/fr/onboarding-4.png)

## Pendant la sortie

- Sous la vitesse, la ligne **Séance** résume la durée, les changements de vitesse, les reconnexions du trainer et la puissance moyenne (en pédalant). Après 30 minutes sans rien, une nouvelle séance commence.
- Une manette sous 15 % de batterie est signalée **une fois par séance** : notification sous Android, bulle de notification sous Windows, menu de la barre des menus sous macOS.
- L'**Accueil** affiche la vitesse virtuelle (par exemple `12 / 24`), le rapport, et l'état des manettes, du trainer, du cardio et de l'application.
- Un bandeau **« Étape x sur 3 »** rappelle ce qui manque ; **Masquer** l'écarte. Une liste **À vérifier** signale les problèmes (manette verrouillée, batterie faible, aucune appli connectée au trainer…) avec un bouton pour les régler.
- Sous Windows, la **vitesse peut s'afficher par-dessus le jeu** : voir [Réglages](reglages.md#superposition-de-la-vitesse-windows).
