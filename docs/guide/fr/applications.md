# Connexion à votre application

🇬🇧 [English version](../en/apps.md) · [← Sommaire](index.md)

La page **Application** choisit comment votre application d'entraînement reçoit les appuis de vos manettes. ShiftBridge parle le protocole ouvert **OpenBikeControl** : dans les réglages de contrôleurs de l'application, choisissez **« ShiftBridge »**.

![Page Application](../images/fr/app.png)

## Quelle connexion choisir ?

Activez au moins une option. Elles peuvent fonctionner ensemble.

| Option | Quand l'utiliser | Nom vu par l'application |
|---|---|---|
| **Wi-Fi / réseau local** | Le choix le plus simple, si l'application est compatible OpenBikeControl en réseau. L'application peut tourner sur le même appareil ou sur un autre appareil du même réseau. | « ShiftBridge » |
| **Bluetooth** | Pour une application qui ne propose que le Bluetooth. Demande un adaptateur Bluetooth capable du rôle « périphérique ». | Le **nom Bluetooth de l'appareil** (nom du PC, par exemple « DESKTOP-AB12 », ou du téléphone) |
| **Avancé → DirCon** | TrainingPeaks Virtual en réseau | « ShiftBridge » suivi d'un code (ex. « ShiftBridge 5D5F ») |

Sous l'option Wi-Fi, ShiftBridge affiche ses **adresses et ports** : utiles pour une application qui demande une adresse manuelle. `127.0.0.1` sert quand l'application tourne sur le même appareil.

### Bluetooth : « ShiftBridge » n'apparaît pas

En Bluetooth, l'application ne voit **pas** « ShiftBridge » mais le **nom Bluetooth de votre appareil**. Ce nom est affiché sur l'Accueil et sous l'option Bluetooth.

Si l'option indique « Non disponible : cet adaptateur Bluetooth ne peut pas être périphérique », votre adaptateur ne sait pas s'annoncer : utilisez **Wi-Fi / réseau local**.

### Wi-Fi : l'application ne trouve pas ShiftBridge

- Les deux appareils doivent être sur le **même réseau** (pas de réseau « invité » isolé).
- Sous Windows, ShiftBridge doit être autorisé dans le **pare-feu** pour les réseaux privés, et votre réseau doit être déclaré *privé*.
- Essayez l'adresse manuelle affichée sous l'option, si l'application en propose une.

## Recettes par application

**TrainingPeaks Virtual**
- Contrôleur : dans les réglages des contrôleurs de TPV, choisissez **ShiftBridge** (Wi-Fi / réseau local ou **Avancé → DirCon**), ou le nom Bluetooth de votre appareil.
- Trainer (si ShiftBridge applique les vitesses) : **ShiftBridge Trainer**, et désactivez le virtual shifting de TPV. Voir [Trainer](trainer.md).

**Les jeux du cycle et autres applications OpenBikeControl**
- Contrôleur : **ShiftBridge** dans la liste des contrôleurs OpenBikeControl.
- Trainer : **ShiftBridge Trainer** si vous utilisez le virtual shifting de ShiftBridge.

**Zwift**
- Zwift n'utilise pas OpenBikeControl : appairez vos manettes **directement dans Zwift**, sans ShiftBridge.

**Application sur le même téléphone Android que ShiftBridge**
- Utilisez **Wi-Fi / réseau local** et l'adresse `127.0.0.1` ; le Bluetooth ne sert pas dans ce cas. Voir [Android](android.md).

## Tester sans manette

**Avancé → Tester sans manette** envoie un appui « Vitesse + » ou « Vitesse − » comme le ferait une manette : à l'application connectée, ou au trainer quand le virtual shifting est actif. Disponible dès qu'une application est connectée.
