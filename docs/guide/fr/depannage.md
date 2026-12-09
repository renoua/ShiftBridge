# Dépannage et signaler un problème

🇬🇧 [English version](../en/troubleshooting.md) · [← Sommaire](index.md)

Commencez par la liste **À vérifier** de l'Accueil : elle signale les problèmes connus (manette verrouillée, batterie faible, trainer non pilotable, aucune appli connectée…) avec un bouton pour les régler.

## Problèmes fréquents

### La manette n'est pas trouvée

- Une manette n'accepte **qu'une connexion à la fois** : fermez Zwift, déconnectez-la du téléphone et du trainer.
- Éteignez-la et rallumez-la, puis appuyez sur un bouton pendant la recherche.
- Vérifiez que le Bluetooth de l'ordinateur est allumé (un bandeau de l'Accueil le signale sinon).
- Une **télécommande multimédia ou de présentation** n'apparaît jamais dans la recherche : voir [Appareils](appareils.md#ma-télécommande-bluetooth-napparaît-pas-dans-la-recherche).

### La Zwift Play se connecte mais aucun bouton ne répond

Le journal répète « aucune notification depuis 6 s, reconnexion ».

- Fermez Zwift et Zwift Companion.
- Vérifiez le micrologiciel de la manette dans Zwift Companion.
- Android : ShiftBridge tente d'appairer la manette ; acceptez la demande si le téléphone en affiche une. Sinon, appairez-la (ou « oubliez-la » si elle y est déjà) dans les réglages Bluetooth, puis rallumez-la.

### La Click v2 / Ride v2 se déconnecte au bout d'une minute

Elle est **verrouillée**. Click v2 : choisissez un mode dans **Appareils → Avancé** (redémarrage de la gauche ou droite seule). Sinon, ouvrez Zwift, connectez-y la manette 10 à 30 s, fermez complètement Zwift, puis revenez dans ShiftBridge. Voir [Appareils](appareils.md#click-v2-et-ride-v2-verrouillées).

### L'application ne voit pas ShiftBridge

- **Wi-Fi / réseau local** : même réseau pour les deux appareils, pare-feu Windows autorisé (réseau privé), ou adresse manuelle.
- **Bluetooth** : cherchez le **nom de votre PC** (ou téléphone), pas « ShiftBridge ». Si l'option affiche « Non disponible », votre adaptateur ne peut pas être périphérique : passez en Wi-Fi.
- Voir [Connexion à votre application](applications.md).

### Les vitesses ne changent pas, ou changent deux fois

- Ouvrez **Touches** en **mode test** : le bouton déclenche-t-il bien l'action attendue ?
- Avec le virtual shifting de ShiftBridge, l'application doit utiliser **« ShiftBridge Trainer »** comme trainer, et son propre virtual shifting doit être **désactivé**.
- **Double changement** : la manette est peut-être aussi appairée dans l'application, ou une manette de jeu est lue à la fois par ShiftBridge et par l'application. N'appairez vos manettes qu'à un seul endroit.
- **Résistance qui double** : désactivez *Envoyer aussi la vitesse à l'appli* (page Trainer → Avancé).
- **Vitesses trop dures** : renseignez votre vrai braquet (grand plateau), ou mesurez-le. Voir [Trainer](trainer.md#votre-braquet).

### Le trainer n'est pas trouvé ou est « non pilotable »

- Fermez l'appli du fabricant et n'appairez pas le trainer dans les réglages du système.
- En Wi-Fi, le trainer doit être sur le même réseau ; sinon, saisissez son adresse IP dans **Avancé**.
- « Non pilotable » : le trainer n'accepte ni FTMS ni FE-C. Connectez l'application directement au trainer.

### Un autre ShiftBridge n'est pas une manette

Deux appareils sous ShiftBridge à proximité (PC et téléphone) s'ignorent : si l'un se connecte tout de même à l'autre, il le refuse et le signale sur la ligne de l'appareil.

### Une touche du clavier ne fait plus rien dans les autres programmes

Elle est assignée dans ShiftBridge et donc **avalée**. Retirez-la de la page Touches, ou décochez *Avaler les touches assignées* (Appareils).

## Journal de diagnostic

**Réglages → Outils → Ouvrir le journal de diagnostic.**

![Page Diagnostic](../images/fr/diagnostic.png)

- **Enregistrer le journal…** : enregistre le journal dans un fichier.
- **Journal détaillé (toutes les trames)** : enregistre les trames Bluetooth brutes, utile pour un appareil mal reconnu.
- **Ajouter une note** : insère un repère dans le journal (« j'appuie sur le bouton latéral gauche ») pour qu'on s'y retrouve.

### Diagnostic à copier

**Copier le diagnostic** copie l'état complet (version, système, sorties, manettes avec firmware et batterie, trainer et compatibilité, réglages, appareils d'entrée vus par Windows) suivi de la fin du journal. Aucune clé d'appairage n'y figure. C'est ce qu'il faut joindre à un rapport de bug.

Les erreurs inattendues sont écrites dans `%APPDATA%\ShiftBridge\crash.log` (Windows).

## Inspecteur Bluetooth

Pour une télécommande ou une manette **non reconnue** ou qui se comporte mal :

1. **Rechercher**, puis choisissez l'appareil ;
2. **Capturer**, puis appuyez sur chaque bouton, un par un ;
3. **Copier** le journal et joignez-le à une issue.

Rien n'est écrit dans l'appareil.

## Signaler un problème

1. Reproduisez le problème, si possible avec le *journal détaillé* activé et des **notes** aux moments clés.
2. **Copier le diagnostic**.
3. Ouvrez une [issue sur GitHub](https://github.com/renoua/ShiftBridge/issues/new) : décrivez ce que vous avez fait, ce que vous attendiez et ce qui s'est passé, indiquez votre manette, votre trainer et votre application, puis collez le rapport.

Le rapport ne contient ni clé d'appairage ni donnée personnelle autre que les noms de vos appareils : relisez-le avant de le publier si besoin.
