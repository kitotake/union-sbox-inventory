# Inventaire Union RP pour s&box

L’interface native utilise C#, Razor et SCSS. Les anciens dossiers `lua/` et `ui/` sont conservés comme prototypes et ne sont pas utilisés par cette interface.

## Utilisation

Ouvrir `union_sbox_inventory.sbproj` dans s&box et lancer `scenes/minimal.scene`. L’inventaire de démonstration s’ouvre au démarrage. Tab l’ouvre et le ferme via l’action `Score`.

- Les cases 1 à 9 sont les mains. Les touches 1 à 9 changent la sélection rapide.
- La hotbar affiche ces mêmes 9 cases en bas de l’écran. La case active s’agrandit et affiche le nom de l’objet.
- La hotbar reste visible lorsque l’inventaire est ouvert. En jeu, elle apparaît après une sélection puis disparaît après 2,5 secondes. La molette change la sélection lorsque l’inventaire est fermé.
- `HotbarSeconds` et `HotbarMouseWheel` règlent la durée et la molette sur `InventoryPanel`. Les cases peuvent être déplacées vers ou depuis la hotbar lorsque l’inventaire est ouvert.
- Les 6 cases suivantes sont le stockage normal. Les 15 places de base restent distinctes dans la logique.
- Un backpack équipé ajoute 6 places dans une section séparée. Vider le sac avant de le retirer.
- Cliquer pour sélectionner, double-cliquer pour utiliser un objet utilisable, ou glisser vers une case. Les actions en bas permettent aussi de déplacer, séparer une quantité et jeter.
- Les quantités sont toujours affichées. L’équipement du sac se fait par un objet prévu à cet effet ou via l’API du joueur.

Les captures de la scène de test se trouvent dans `docs/inventory-preview.png` et `docs/hotbar-preview.png`.

## Configuration

Placer `InventoryComponent` sur le joueur et `ScreenPanel` / `InventoryPanel` sur un objet d’interface. Les capacités des mains, du stockage et du sac sont fixes. Les poids maximaux des stockages sont configurables sur le joueur.

Le composant détecte le modèle du personnage dans ses enfants. `CharacterBody` permet de le choisir explicitement. Le modèle de sac par défaut est un sac tactique de s&box. Pour un autre modèle, renseigner `BackpackModel`. Désactiver `BackpackUsesBoneMerge` pour attacher un modèle rigide à `BackpackBone`, puis ajuster `BackpackOffset` et `BackpackAngles`.

Créer des ressources `.item` avec un identifiant unique. Les champs comprennent le nom, la description, l’icône, la catégorie, le poids en grammes, la quantité maximale, les options d’utilisation et de séparation. `ConsumeOnUse` permet de conserver un objet après utilisation. `EquipsBackpack` permet à un objet utilisable d’équiper un sac. Un joueur ne peut posséder qu’un sac équipé ou rangé à la fois.

Les listes `StarterHands` et `StarterPockets` ajoutent des objets de départ dans les mains et le stockage. Les icônes de démonstration sont générées par `tools/GenerateItemIcons.ps1`.

Pour les objets jetés, définir `DropPrefab` ou `WorldModel` sur la ressource. Sans modèle configuré, un objet générique est créé au sol. Les objets déposés peuvent être récupérés par interaction si le stockage normal dispose de place.

## Intégration au gameplay

- `Give(item, quantité)` ajoute des objets au stockage normal.
- `SetBackpackOwned(bool)` attribue ou retire un sac côté hôte.
- `SetBackpackEquipped(bool)` équipe ou retire un sac possédé. Le retrait exige un sac vide.
- `SelectedHand` contient l’index sélectionné, de 0 à 8. L’événement `HandSelected` signale la sélection côté hôte.
- `ItemUsed` permet au gamemode d’appliquer l’effet d’un objet utilisé.
- `StorageComponent` conserve le fonctionnement des coffres.

Les données sont conservées en mémoire. La persistance et l’intégration au gamemode Union RP restent à brancher.

## Base DXRP

Le projet cible `dxura.rp`. La définition locale se trouve dans
`Assets/addons/union/union-inventory/union-inventory.dxaddon` et le service Breen
dans `Assets/scripts/UnionInventoryService.csx`. Le service écrit un message au
démarrage de DXRP. Les sources C# dans `Code/` restent disponibles comme référence ;
elles ne sont pas incluses comme assembly dans un addon Workshop. L’interface et
la logique d’inventaire existantes restent à porter vers Breen pour fonctionner dans DXRP.

Dans s&box, choisir **Tools → Union → Open DXRP scene**, puis Play. Le menu
monte `dxura.rp` dans l’éditeur et ouvre la copie locale
`scenes/union_dxrp.scene`, configurée avec `thieves.rpdowntown3t`.
Pour distribuer l’addon, publier depuis s&box, créer l’addon sur le portail DXRP,
aligner `AddonId` sur l’identifiant de la définition attendue par le portail,
importer la définition et enregistrer une révision brouillon. Le serveur doit
charger l’élément Workshop et le mode de jeu de test doit référencer la révision.

## Vérification

Depuis la racine du projet, lancer `dotnet run --project tests/Core.Tests` pour les tests des transferts et des limites de pile.

## Passerelle d’objets et sacs à dos

Objets natifs, fournisseurs externes et trois modèles de sacs : voir `docs/RAPPORT_PASSERELLE_SACS.md`. Le sac de base a 6 cases, les autres 12 et 24.
