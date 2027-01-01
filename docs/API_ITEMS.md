# Objets : sources, règles et API

Validé contre des substituts seulement : rien n'a été compilé ni joué dans s&box ou DXRP.

## Sources

| Préfixe | Origine | Comportement |
| --- | --- | --- |
| aucun | Ressources `.item` d'Union | Inchangé |
| `sbox:` | Prefabs natifs `BaseInventoryItem` | Rangement et dépôt ; non équipables |
| `dxrp:equipment/` | Équipements du mode de jeu DXRP | Ranger retire l'arme de DXRP, l'utiliser la lui rend (munitions, skin, article de boutique conservés) |
| `dxrp:entity/` | Entités du mode de jeu DXRP | Objet **neuf** qui apparaît à l'utilisation, limite DXRP respectée. Une entité déjà posée ne se ramasse pas |

L'inventaire de compte DXRP (vêtements, accessoires, skins...) reste géré par le portail : il n'est pas copié.

## Configurer les objets DXRP

1. Lancer le serveur, puis exécuter `union_items_report` (hôte). Le rapport est écrit dans `Data/union-inventory/items-report.md` ; `item-overrides.json` reçoit une ligne par objet sans poids.
2. Saisir les poids (en grammes), puis relancer `union_items_report`.

```json
{
  "DefaultWeight": 1500,
  "KeepEquipmentOnArrest": false,
  "Items": { "dxrp:entity/0123...": { "Name": "rappel", "Weight": 300 } }
}
```

`DefaultWeight` ne vaut que pour les équipements (et les autres sources qui l'acceptent) : **une entité n'est activée que par son propre poids**, car il peut s'agir d'une imprimante ou d'un laboratoire. Sans poids, un objet DXRP reste refusé. Aucun poids n'est inventé.

## Commandes

| Commande | Qui | Effet |
| --- | --- | --- |
| `union_store` | joueur | Range l'arme tenue en main (`bind k union_store`) |
| `union_give <id> [quantité]` | hôte | Donne un objet du catalogue |
| `union_items_report` | hôte | Diagnostic et fichier de compléments |

Sous DXRP, la barre Union se sélectionne avec **1 à 9** ou la **molette**, et DXRP ne change plus d'équipement avec elles. **Alt + chiffre** laisse l’action à DXRP (sauf si l'addon union-sbox-RTM bloque ces touches). Une case vide se sélectionne et range l'arme sortie. Quand DXRP verrouille l'équipement (objet saisi, table de jeu), il garde ces touches. Elles sont ignorées pendant la saisie de texte.

## Règles DXRP appliquées aux objets `dxrp:` rangés

| Situation | Équipements | Entités |
| --- | --- | --- |
| Mort, `DropPocketsOnDeath` actif | posés au lieu de la mort | idem |
| Mort, réglage inactif, ou mort en prison / mini-jeu | conservés | conservées |
| Changement de métier, `DropPocketsOnJobChange` actif | posés | idem |
| Arrestation | posés au lieu d'arrestation (`KeepEquipmentOnArrest: true` pour conserver) | conservées |
| Mort ou entravé (`Restricted`) | aucune manipulation d'inventaire possible | idem |

Rien n'est détruit. Les dépôts forcés n'expirent pas, mais les objets au sol ne survivent pas à un redémarrage. Les objets Union et natifs ne sont pas concernés par ces règles.

DXRP n'a pas de fouille des joueurs par la police. La consultation de poche réservée à l'équipe (`ViewPocket`) ne voit pas l'inventaire Union.

## Ajouter une source (addon)

```csharp
public sealed class MesObjets : IInventoryItemProvider, IInventoryItemBehavior, IItemDiagnostics
{
    public string ProviderId => "monaddon";               // préfixe des Id : monaddon:...
    public IEnumerable<ItemType> GetItems( Action<string> report )
    {
        yield return new ItemType( "cle", "Clé", MaxStack: 1, Weight: -1, Usable: true ); // -1 : à saisir
    }
    public bool CanUse( InventoryComponent inventory, ItemStack item ) => true;   // sans effet de bord
    public bool Use( InventoryComponent inventory, ItemStack item ) => true;      // false : rien fait, objet rendu
    public IEnumerable<IncompatibleItem> Incompatible => Array.Empty<IncompatibleItem>();
}

UnionItems.Register( new MesObjets() );          // côté hôte, au démarrage
InventoryComponent.ReloadCatalog( Game.ActiveScene ); // après un changement de contenu
```

- `Use` est appelé sur l'hôte **après** la sauvegarde du retrait. S'il renvoie `true`, l'objet est consommé. S'il agit puis échoue, il doit renvoyer `true` ou annuler lui-même son action, sinon l'objet serait dupliqué.
- `ItemType` porte aussi `BuyPrice`, `SellPrice`, `CanDrop`, `CanStore`.
- `ItemStack.Data` conserve l'état propre à un exemplaire : il suit le coffre, le sol et la sauvegarde.

**Limite de distribution :** un addon DXRP publié ne peut pas encore référencer l'assembly Union. Cette API n'est utilisable que dans le même projet.

## Sauvegarde et armes

L'inventaire est sauvegardé par SteamID dans `Data/union-inventory/characters/`. Un coffre doit avoir un `PersistenceKey` (GUID) pour rester accessible.

Inventaire fermé, la touche d'une case contenant une arme la met en main ; la même touche la range. Une arme **en main** appartient à DXRP : elle n'est pas dans la sauvegarde Union.

### Variantes d'entités DXRP

Plusieurs entités du mode de jeu peuvent partager un même contenu d'addon (imprimantes bronze, argent, or et diamant ; contenants eau, chanvre et terre). Chacune utilise alors comme identifiant l'`Id` de son propre contenu de mode de jeu : `dxrp:entity/<GameModeAddonContentId>`. Les autres entités gardent `dxrp:entity/<AddonContentId>`.
