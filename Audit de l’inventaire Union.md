# Audit de l’inventaire Union

Claude · 31 décembre 2026 · archive `union-sbox-inventory_1.zip` · aucun fichier du projet modifié

## Diagnostic général

**Dans l’archive actuelle, l’inventaire ne peut pas fonctionner sous DXRP.** Trois ruptures suffisent chacune à le bloquer :

1. La passerelle `Assets/scripts/UnionInventoryService.csx` n’est plus là (seul son `.meta` reste). Aucun joueur ne reçoit `InventoryComponent`.
2. Dans `inventaire.scene`, l’objet `Union Inventory UI` n’a plus qu’un `ScreenPanel`, sans `InventoryPanel`. `union_dxrp.scene` n’a pas d’interface du tout.
3. Même avec la passerelle, rien ne fournissait le GUID du personnage : l’inventaire restait verrouillé.

S’ajoute un problème dont la cause **n’est pas établie** : en jeu, s&box répond `TypeLibrary could not find UnionInventory.InventoryPanel`.

### Ce que j’ai vérifié, et ce que je n’ai pas pu vérifier

J’ai lu les parties principales du code, les scènes et les scripts, et lancé les tests avec .NET 8 contre des substituts de s&box. **Je n’ai ni compilé avec s&box ni joué.** Tout ce qui touche à l’affichage, à la souris, au réseau et à DXRP reste à confirmer en jeu.

| Suite de tests | Résultat |
| --- | --- |
| Core | 80 lignes OK |
| Game | 64 lignes OK, 0 échec |
| Inventory.Functional | 24 lignes OK |
| Dxrp | Ne compile pas : la passerelle manque et le nouveau script `UnionHideLoadoutBar.csx` n’est pas couvert par les substituts |
| DxrpItems | Ne compile pas : le code DXRP est dans `Dxrp.desactive/` |

Attention : `PlayerInventory` et `InventoryServer` sont testés mais **jamais utilisés par le jeu**. Une partie des 80 tests Core ne dit donc rien sur ton inventaire.

## Causes racines, par priorité

### 1. Critique : passerelle absente

- **Fichier et méthode** : `Assets/scripts/UnionInventoryService.csx`, `OnPlayerSpawnedHost`.
- **Cause** : le fichier manque dans l’archive.
- **Conséquence** : pas d’`InventoryComponent` sur le joueur, pas de sauvegarde à la déconnexion.
- **Correction** : restaurer le script depuis l’archive précédente.
- **Validation** : la console affiche `passerelle DXRP démarrée` puis `composant prêt`.

### 2. Critique : interface absente des scènes

- **Fichiers** : `Assets/scenes/inventaire.scene`, `union_dxrp.scene`.
- **Méthode** : aucune, c’est la configuration des scènes.
- **Cause** : le composant n’a pas été enregistré après suppression de l’ancien, ou n’a jamais été ajouté.
- **Conséquence** : **I** ne fait rien.
- **Correction** : ajouter `InventoryPanel` hors lecture et enregistrer, ou le faire créer par la passerelle.
- **Validation** : l’indication `I · Inventaire` apparaît en bas de l’écran au lancement.

### 3. Critique : classes introuvables en jeu (cause à établir)

- **Fichiers** : `union_sbox_inventory.sbproj`, `Code/`.
- **Constat** : le projet est un `addon` de `dxura.rp`. Les classes ont été trouvées à certains lancements et pas à d’autres.
- **Hypothèse** : le code de `Code/` n’est pas chargé de façon fiable dans la partie DXRP. Ton `README.md` indique aussi qu’il n’est pas inclus dans un addon Workshop.
- **Conséquence** : impossible d’ajouter ou de relire les composants ; une publication ne les contiendrait pas.
- **Correction** : tester d’abord le code seul (projet d’essai sans DXRP), puis porter l’inventaire là où DXRP le compile.
- **Validation** : `InventoryPanel` disponible en lecture après trois redémarrages de s&box.

### 4. Critique : personnage jamais lié

- **Fichiers et méthodes** : `InventoryComponent.Persistence.cs`, `IsReady` et `LoadCharacterInventory`.
- **Cause** : `RequireCharacter` vaut `true` et aucun code extérieur n’appelle `BindCharacter`.
- **Conséquence** : utiliser, déplacer, ramasser, jeter et ouvrir un coffre sont refusés ; rien n’est sauvegardé.
- **Correction** : appeler `BindCharacter(player, guid)` depuis le système de personnages. Le code de Union Framework n’est pas dans l’archive : il me le faut, avec la façon d’obtenir ce GUID.
- **Validation** : la console affiche `personnage … chargé`.

### 5. Élevée : objets DXRP désactivés

- **Fichier et méthode** : `Dxrp.desactive/DxrpItems.cs`, constructeur de `DxrpItemBridge`.
- **Cause** : le dossier est hors de `Code/`, la source DXRP n’est jamais enregistrée.
- **Conséquence** : aucun objet DXRP dans le catalogue ; pas de règles de mort ni d’arrestation ; pas de touche Alt pour la barre.
- **Correction** : réintégrer le code une fois les points 1 à 4 réglés, puis traiter ses erreurs de compilation.
- **Validation** : `union_items_report` liste des objets DXRP.

### 6. Élevée : composant créé côté hôte sans réplication (à confirmer)

- **Fichier et méthode** : passerelle, `OnPlayerSpawnedHost` et `BindCharacter`.
- **Cause** : `Components.Create` après l’apparition réseau du joueur, sans `Network.Refresh()`.
- **Conséquence probable** : un client distant n’a pas le composant, donc ni interface ni RPC. L’hôte seul semblerait fonctionner.
- **Correction** : rafraîchir l’objet réseau après la création, ou placer le composant dans le prefab du joueur.
- **Validation** : essai à deux joueurs, sur le client non hôte.

### 7. Élevée : objets consommés sans effet

- **Fichier et méthode** : `InventoryComponent.cs`, `ApplyUse`.
- **Cause** : personne ne s’abonne à `ItemUsed`.
- **Conséquence** : pain, eau et trousse de soin disparaissent sans rien faire.
- **Correction** : brancher un effet par objet.
- **Validation** : la faim ou la santé change après usage.

### 8. Moyenne : boutons Jeter et Supprimer absents

- **Fichier et méthode** : `InventoryPanel.razor`, `DropCurrent` jamais appelée, `Delete` sans appelant.
- **Cause** : la zone d’actions n’a que Utiliser, Déplacer et Séparer.
- **Conséquence** : on ne jette que par glisser vers le bas ; on ne supprime pas.
- **Correction** : ajouter les deux boutons, avec confirmation pour supprimer.
- **Validation** : jeter puis supprimer une pile.

### 9. Moyenne : conflit avec les touches de DXRP

- **Fichiers et méthodes** : `InventoryBackpackVisual.cs`, `OnUpdate` ; `InventoryPanel.razor`, `OnUpdate`.
- **Cause** : `HotbarModifier` n’est défini que par le code DXRP désactivé.
- **Conséquence** : les chiffres 1 à 9 agissent sur les deux systèmes. `UnionHideLoadoutBar.csx` masque la barre DXRP mais son commentaire confirme que ses touches restent actives.
- **Correction** : réactiver le modificateur Alt.
- **Validation** : appuyer sur 2 ne change que la barre Union avec Alt.

### 10. Moyenne : échec silencieux de l’interface

- **Fichier et méthode** : `InventoryPanel.razor`, rendu principal et `OnUpdate`.
- **Cause** : sans vue reçue, seule l’indication reste affichée, sans message.
- **Conséquence** : **I** semble mort.
- **Correction** : afficher « inventaire indisponible » ou « aucun personnage chargé ».
- **Validation** : ouvrir sans personnage.

### 11. Faible : autres écarts

- `UnionNativePickup` n’est attaché à aucun joueur : les objets natifs ne sont pas ramassables. `SandboxItems.cs`.
- Aucune scène ne contient de `StorageComponent` : les coffres ne sont pas testables. Un coffre exige `PersistenceKey` et `PublicAccess` ou `CanAccess`.
- Aucune économie n’est fournie (`InventoryComponent.Economy`) : achat de sacs indisponible.
- `StoragePanel.razor` n’est pas utilisé.
- `minimal.scene` garde l’ancien réglage `OpenAction`.
- Chaque changement de main écrit la sauvegarde (`ApplyHandSelection`), y compris à la molette.

Pour chacun : brancher ou retirer l’élément après les priorités ci-dessus, puis le vérifier en jeu.

## Fonctionnalités

**Aucune n’est confirmée fonctionnelle en jeu.** « Code présent » signifie que le chemin existe à la lecture. Sous DXRP, toutes sont aujourd’hui bloquées par les points 1 à 4.

| Fonction | État du code | Où | Essai à faire |
| --- | --- | --- | --- |
| Ouvrir et fermer avec I | Code présent | `InventoryPanel.OnUpdate` | Appuyer deux fois sur I |
| Mains, poches, joueur | Code présent | `InventoryComponent.Push` | 9 mains et 6 poches visibles |
| Sac : équiper | Partiel | `ApplyUse`, `RequestBackpackEquipped` | Utiliser l’objet sac ; aucun bouton pour retirer le sac |
| Sac : emplacements | Code présent | `Push` | 6 cases si équipé |
| Icônes | Code présent | `ItemSlot.OnParametersSet` | Vérifier les 7 objets |
| Sélection | Code présent | `SelectSlot` | Cliquer une case |
| Déplacer | Logique testée | `TransferService.MoveDetailed` | Bouton puis destination |
| Glisser-déposer | Non vérifiable ici | `ItemSlot`, `DropOn` | Glisser entre les zones |
| Diviser et fusionner | Logique testée | `ConfirmSplit`, `TransferService` | Séparer l’eau puis la refusionner |
| Utiliser | Partiel | `ApplyUse` | Point 7 |
| Supprimer | Inaccessible | `RequestDelete` | Point 8 |
| Jeter | Partiel | `DropFromZone`, `ApplyDrop` | Glisser vers le bas |
| Ramasser | Code présent | `WorldInventoryItem.Press` | Touche Utiliser, à vérifier avec le joueur DXRP |
| Barre rapide et chiffres | Conflit sous DXRP | `SelectHand` | Point 9 |
| Molette | Conflit possible | `InventoryPanel.OnUpdate` | Tourner inventaire fermé |
| Poids | Logique testée | `Container`, `WeightRing` | Comparer à la somme |
| Coffres | Non testable | `StorageComponent` | Placer un coffre |

## Intégration DXRP

Découverte, catalogue, identifiants, noms, icônes, catégories, poids et comportements des objets DXRP sont écrits dans le code désactivé. **Aucune des sept étapes (récupérer, ajouter, afficher, déplacer, utiliser, sauvegarder, restaurer) n’est disponible aujourd’hui.** Les noter « compatibles » demanderait un essai en jeu, objet par objet. Un objet DXRP sans poids est aussi refusé tant que le poids n’est pas saisi.

## Multijoueur et serveur

À la lecture, les demandes passent par des RPC vers l’hôte, contrôlent le propriétaire, limitent la fréquence, comparent les révisions des cases et, pour le ramassage et le sac, le numéro de session. Je n’ai pas repéré de duplication évidente dans les chemins lus.

- Risque principal : la réplication du composant (point 6).
- Une demande refusée par le limiteur ou le contrôle de propriété ne renvoie rien. L’interface affiche « Aucune réponse » après 8 s.
- La main sélectionnée est affichée avant confirmation : elle peut diverger si l’hôte refuse.
- Test nécessaire : deux joueurs, même coffre, transferts simultanés.

## Sauvegarde

L’écriture utilise deux copies avec somme de contrôle et un journal pour les transferts avec un coffre. Les tests contre substituts passent, mais **en jeu rien n’est sauvegardé sans personnage lié**. La déconnexion et la reconnexion dépendent de la passerelle absente. Les objets posés au sol ne survivent pas à un redémarrage.

## Interface Razor

La compilation Razor n’a pas été vérifiée. À la lecture, le rafraîchissement repose sur `Version` et `BuildHash`. Les problèmes relevés sont les points 2, 8 et 10. Le glisser-déposer doit être essayé à la souris.

## Plan de correction

1. **Isoler** : lancer le projet d’essai sans DXRP, scène `minimal.scene`. S’il échoue, corriger le code seul avant tout le reste.
2. **Rétablir** : restaurer la passerelle et l’interface (points 1 et 2).
3. **Résoudre le chargement des classes sous DXRP** (point 3). Ce résultat décide s’il faut porter le code.
4. **Lier les personnages** (point 4), après réception du code de Union Framework.
5. **Multijoueur** (point 6), à deux joueurs.
6. **Objets DXRP et touches** (points 5 et 9).
7. **Jouabilité** (points 7, 8, 10 et 11).

Aucune correction n’est commencée. J’attends ton accord sur ce plan.
