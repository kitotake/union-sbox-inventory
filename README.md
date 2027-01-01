# Inventaire Union RP pour s&box

Deux versions vivent dans ce dépôt :

| Version | Dossier | Usage |
|---|---|---|
| **Scripts `.csx`** | `csx/` | **Celle à utiliser.** La seule qui marche sur un serveur DXRP |
| C# | `Code/` | Référence. Elle ne marche que dans l’éditeur : DXRP ne charge pas le C# d’un addon publié |

## Version `.csx`

Mains, poches, trois sacs, objets au sol, coffres, vendeurs, marché noir et panneau d’administration.

| Touche | Effet |
|---|---|
| I | Ouvrir l’inventaire |
| 1 à 9, molette | Choisir une case de main |
| K | Ranger l’arme tenue |
| F7 | Administration (permission `admin`) |

- **Essayer :** ouvrir `csx/union_inventory_csx.sbproj` dans s&box. Ne pas activer les deux versions en même temps.
- **Tout le détail :** [csx/REPRISE.md](csx/REPRISE.md) — fichiers, règles, sauvegardes, résultats et limites.
- **État au 1er janvier 2027 :** 118 tests réussis hors du jeu, et essais en jeu seul, par script. Pas encore essayée à deux joueurs.

---

# Version C# (référence)

La suite de cette page ne concerne que la version C#. Son interface utilise Razor et SCSS. Le dossier `ui/` est une ancienne démo web, qui ne sert pas au jeu.

## Utilisation

Ouvrir `union_sbox_inventory.sbproj` dans s&box et lancer `scenes/minimal.scene`. L’inventaire de démonstration s’ouvre au démarrage. La touche `I` (propriété `OpenKey`) l’ouvre et le ferme.

- Les cases 1 à 9 sont les mains. Les touches 1 à 9 changent la sélection rapide, case vide comprise.
- La hotbar affiche ces mêmes 9 cases en bas de l’écran. La case active s’agrandit et affiche le nom de l’objet.
- La hotbar reste visible lorsque l’inventaire est ouvert. En jeu, elle apparaît après une sélection puis disparaît après 2,5 secondes. La molette change la sélection lorsque l’inventaire est fermé.
- `HotbarSeconds` et `HotbarMouseWheel` règlent la durée et la molette sur `InventoryPanel`. Les cases peuvent être déplacées vers ou depuis la hotbar lorsque l’inventaire est ouvert.
- Les 6 cases suivantes sont le stockage normal. Les 15 places de base restent distinctes dans la logique.
- Un backpack équipé ajoute 6 places dans une section séparée. Vider le sac avant de le retirer.
- Cliquer pour sélectionner, double-cliquer pour utiliser un objet utilisable, ou glisser vers une case. Les actions en bas permettent aussi de déplacer et séparer une quantité ; pour jeter, tirer l’objet vers le bas.
- Les quantités sont toujours affichées. L’équipement du sac se fait par un objet prévu à cet effet ou via l’API du joueur.

Les captures de la scène de test se trouvent dans `docs/inventory-preview.png` et `docs/hotbar-preview.png`.

## Objets DXRP

Équipements et entités du mode de jeu sont intégrés au catalogue. Poids à saisir, commandes, règles de mort et d'arrestation, API pour les addons : voir `docs/API_ITEMS.md`. Sous DXRP, la barre se sélectionne avec 1 à 9 ou la molette ; les mains, Build et le Tool Gun se prennent avec la roue d'outils (X, addon union-sbox-RTM). Sans la roue, Alt + chiffre laisse l’action à DXRP.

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

La persistance est active dès qu’un personnage est chargé. L’intégration à Union RP et DXRP reste à terminer : voir [docs/INTEGRATION_ET_API.md](docs/INTEGRATION_ET_API.md) et [docs/SAUVEGARDES.md](docs/SAUVEGARDES.md).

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

Depuis la racine, avec le SDK .NET 11 :

```
dotnet run --project tests/Core.Tests
dotnet run --project tests/Game.Tests
dotnet run --project tests/Inventory.Functional.Tests
dotnet run --project tests/Dxrp.Tests
dotnet run --project tests/DxrpItems.Tests
```

Avec un SDK plus ancien, définir la variable d’environnement `TestFramework=net8.0`. Ces tests ne remplacent pas une compilation s&box.

## Chemins de compilation

s&box est cherché dans `SBOX_PATH`, puis dans la bibliothèque Steam relative au projet, puis dans l’installation par défaut. L’assembly DXRP est pris dans `.sbox/bin` ou via `DxrpAssembly`. s&box peut régénérer les `.csproj` à l’ouverture : vérifier alors ces chemins.

## Passerelle d’objets et sacs à dos

Objets natifs, fournisseurs externes et trois modèles de sacs : voir `docs/RAPPORT_PASSERELLE_SACS.md`. Le sac de base a 6 cases, les autres 12 et 24.

## Correctifs d’audit

Voir [docs/CORRECTIFS_PHASE_A_B.md](docs/CORRECTIFS_PHASE_A_B.md) : accès aux coffres, chargement du personnage et interface d’économie ont changé.
