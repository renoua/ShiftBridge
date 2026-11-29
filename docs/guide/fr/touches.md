# Touches

🇬🇧 [English version](../en/buttons.md) · [← Sommaire](index.md)

La page **Touches** décide de ce que fait chaque bouton. Le voyant à gauche d'un bouton s'allume quand vous appuyez dessus : pratique pour savoir lequel est lequel.

![Page Touches](../images/fr/buttons.png)

## Changer l'action d'un bouton

Les boutons sont groupés par appareil (Zwift Click, Manette droite, Manette gauche, Clavier & manettes…). Pour chacun, choisissez l'action dans la liste déroulante. Les actions sont rangées par catégorie :

| Catégorie | Exemples |
|---|---|
| **Vitesses** | Vitesse supérieure, Vitesse inférieure, Vitesse centrale, Aller à la vitesse…, Monter / Descendre de X vitesses… |
| **Navigation** | Haut, Bas, Gauche, Droite, Valider, Retour, Menu, Accueil, Tourner à gauche / à droite |
| **Social** | Émote, Push-to-talk, Capture d'écran |
| **Entraînement** | Augmenter / Diminuer la difficulté, Passer l'intervalle, Intervalle précédent, Pause, Reprendre, Tour (lap), Demi-tour, Changer de mode |
| **Vue** | Changer de caméra, Afficher/masquer le HUD, Afficher/masquer la carte |
| **Power-ups** | Power-up 1, 2, 3 |

Les actions de vitesse sont traitées par ShiftBridge (et appliquées au trainer quand le virtual shifting est actif) ; les autres sont transmises à l'application d'entraînement, qui décide de celles qu'elle prend en charge.

- **Aller à la vitesse…** saute directement à une vitesse (1 à 24).
- **Monter / Descendre de X vitesses…** change de plusieurs vitesses en un appui (1 à 23).

**Réinitialiser** (en haut à droite) remet le profil affiché aux assignations par défaut.

## Répétition sur appui long

Pour « vitesse + » et « vitesse − », la case **Répéter** enchaîne les changements tant que la touche reste enfoncée. La cadence se règle dans **Vitesse de répétition** (en haut de la page) : Lente, Normale, Rapide (par défaut) ou Très rapide.

## Mode test

**Mode test (rien n'est envoyé à l'appli)** : appuyez sur un bouton, l'action qu'il déclenche s'affiche à côté. Rien n'atteint l'application et la vitesse ne change pas. Le mode test se coupe quand vous quittez la page.

## Ajouter une touche (clavier, télécommande, manette de jeu)

Sous Windows, après avoir activé le clavier ou les manettes de jeu dans [Appareils](appareils.md#clavier-télécommandes-et-manettes-de-jeu-windows) :

1. **Ajouter une touche** ;
2. appuyez sur la touche ou le bouton voulu (le clavier est suspendu pendant la capture) ;
3. choisissez son action.

Une touche ajoutée peut être retirée avec le bouton **✕ (Retirer cette touche)**. Si une télécommande ne réagit pas, le [rapport de diagnostic](depannage.md#rapport-de-diagnostic) liste ce que Windows voit de vos appareils.

## Profils par application

Vous pouvez avoir des assignations différentes pour chaque application d'entraînement :

1. connectez l'application à ShiftBridge : la carte du haut affiche « Appli détectée : … » ;
2. cliquez sur **Créer un profil pour …** ;
3. modifiez les assignations : elles s'appliquent à ce profil seulement.

Un profil est utilisé **automatiquement** tant que son application est connectée ; les autres applications utilisent le profil **Par défaut**. La liste **Profil modifié** choisit le profil que vous éditez ; **Supprimer ce profil** le retire.

Certaines applications n'annoncent jamais leur nom : dans ce cas, seul le profil par défaut est disponible.

### Réglages du trainer propres à une application

Dans un profil d'application, **Réglages du trainer propres à cette appli** permet d'avoir un nombre de vitesses, un braquet ou un choix « Laisser l'appli gérer les vitesses » différents. Tant que cette application est connectée, ils remplacent ceux de la page [Trainer](trainer.md) ; ils reviennent quand elle se déconnecte.
