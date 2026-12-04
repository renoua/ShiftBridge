# Trainer et vitesses virtuelles

🇬🇧 [English version](../en/trainer.md) · [← Sommaire](index.md)

Le **virtual shifting** (vitesses virtuelles) simule un dérailleur : votre vélo reste sur un seul pignon, et la résistance du trainer change comme si vous changiez de vitesse.

ShiftBridge peut l'appliquer lui-même, même si votre application d'entraînement ne le propose pas. Pour cela, il se connecte à votre trainer et le **republie sous le nom « ShiftBridge Trainer »** : votre application se connecte à ce trainer-là, et ShiftBridge ajuste la résistance au passage.

![Page Trainer](../images/fr/trainer.png)

## Mettre en route

1. **Libérez le trainer** : fermez l'appli du fabricant sur votre téléphone, et ne l'appairez ni dans votre application d'entraînement ni dans les paramètres Bluetooth du système. Un trainer n'accepte en général qu'un seul contrôleur.
2. Page **Trainer → Connexion au trainer**, choisissez :
   - **Wi-Fi** pour un trainer en réseau (DirCon : Wahoo KICKR, etc.) → **Rechercher le trainer**. Le trainer doit être allumé et sur le même réseau. S'il n'est pas trouvé, saisissez son adresse dans **Avancé → Adresse manuelle (IP et port)**.
   - **Bluetooth** → **Rechercher en Bluetooth** (pédalez un peu pour réveiller le trainer).
3. Sélectionnez votre trainer dans la liste, puis **Activer le virtual shifting**.
4. Dans votre application d'entraînement, choisissez **« ShiftBridge Trainer »** comme trainer (puissance, cadence et trainer pilotable), et **désactivez son propre virtual shifting**.

**Activer automatiquement au lancement de ShiftBridge** rétablit le virtual shifting avec le dernier trainer, à la dernière vitesse utilisée.

Si le trainer se déconnecte, ShiftBridge le reconnecte ; votre application reste connectée à « ShiftBridge Trainer » pendant ce temps.

## Trainer injoignable

Après 30 secondes sans réponse, l'Accueil, la page Trainer et la superposition signalent **Trainer injoignable**, avec la durée, le nombre d'essais et quoi vérifier :

| Conseil affiché | Que faire |
|---|---|
| *Introuvable sur le réseau* | Le trainer est éteint, en veille ou sur un autre réseau. |
| *Visible sur le réseau mais il refuse la connexion* | Une autre appli y est connectée : fermez l'appli du fabricant ou Zwift reliée en Bluetooth. |
| *Plusieurs trainers possibles* | Choisissez le vôtre sur la page Trainer. |

ShiftBridge continue d'essayer (toutes les minutes au bout de 2 minutes) ; **Relancer** essaie tout de suite. La vitesse choisie pendant la coupure est appliquée à la reconnexion.

## Compatibilité du trainer

Une fois le virtual shifting actif, la section repliable **Compatibilité du trainer** indique comment il est piloté (FTMS ou FE-C), qui applique les vitesses, si la simulation de pente, le mode ERG et la cadence sont annoncés, et les services non relayés à l'appli.

## Votre braquet

Indiquez le **plateau** et le **pignon** sur lesquels est la chaîne (Zwift Cog : 14 dents, 18 sur les Elite). Zwift recommande le petit plateau ; avec un grand plateau, renseignez-le, sinon les vitesses virtuelles seraient trop dures.

Vous ne savez pas ? **Avancé → Mesurer mon braquet** : le virtual shifting actif, pédalez régulièrement entre 60 et 110 tr/min sans changer de braquet (15 s au plus), puis **Utiliser la mesure**.

**Nombre de vitesses** : moins de vitesses donne des écarts plus grands entre elles. La plage reste la même, du rapport le plus léger au plus dur.

## Qui applique les vitesses ?

L'Accueil indique le mode en cours, sous la vitesse :

| Affiché | Signification |
|---|---|
| **Appliquée par le trainer** | *Mode natif Zwift* : le trainer applique lui-même la vitesse (trainers compatibles avec le virtual shifting de Zwift). |
| **Pente adaptée par ShiftBridge** | ShiftBridge modifie la pente envoyée au trainer (FTMS, ou FE-C pour les Tacx). Fonctionne avec la plupart des trainers pilotables. |
| **Vitesses gérées par l'appli** | Option *Laisser l'appli gérer les vitesses* : le trainer est relayé sans modification. |
| **Virtual shifting arrêté** | La vitesse n'est pas appliquée. |

Un trainer qui n'accepte **ni FTMS ni FE-C** est signalé « non pilotable » : connectez alors l'application directement au trainer ; les appuis de vitesse partent vers l'application.

Les trainers Tacx sans FTMS (NEO Smart…) sont pilotés par **FE-C sur Bluetooth** (expérimental).

## Options avancées

| Option | Effet |
|---|---|
| **Laisser l'appli gérer les vitesses** | Décoché (recommandé) : ShiftBridge applique les vitesses, l'application ne les voit pas. Coché : ShiftBridge transmet + et − à l'application, qui gère ses propres vitesses virtuelles. |
| **Mode natif Zwift** | Le trainer applique la vitesse via le protocole de Zwift (non officiel). Si le trainer ne le propose pas, ShiftBridge revient tout seul à la méthode FTMS. |
| **Poids du cycliste / du vélo** | Transmis au trainer en mode natif. |
| **Envoyer aussi la vitesse à l'appli** | Expérimental. Si la résistance double, désactivez-le. |
| **Pente seule** | À activer si votre trainer ignore le roulement et la traînée de la simulation. |

> **Une manette, un seul endroit.** Si vos manettes sont aussi appairées dans l'application (TrainingPeaks Virtual, MyWhoosh…), elles y changent les vitesses de leur côté et les changements se cumulent.

## Rien ne se passe dans l'application ?

Quand le virtual shifting est actif mais qu'aucune application n'utilise « ShiftBridge Trainer », la page affiche une liste de vérifications :

1. dans l'application, choisissez **« ShiftBridge Trainer »** comme trainer, et non votre trainer sous son propre nom ;
2. désactivez le virtual shifting de l'application ;
3. fermez l'appli du fabricant du trainer et n'appairez pas le trainer dans les réglages du système.

Le diagnostic du trainer (services détectés, compatibilité) est dans le [journal de diagnostic](depannage.md#journal-de-diagnostic).
