using Dxura.RP.Game;
using Dxura.RP.Shared;
using Sandbox;
using UnionInventory;

int failed = 0;
void Check( string name, bool ok ) { Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} {name}" ); if ( !ok ) failed++; }

// --- catalogue : données de test (les vraies viennent du portail DXRP)
var contentId = Guid.NewGuid();
var content = new GameModeAddonContentDto { Id = Guid.NewGuid(), AddonContentId = contentId, Name = "Arme de test",
	Grouping = "Primary", IconPath = "icons/test.png", PrimaryReference = "test.prefab" };
var equipment = new GameModeEquipmentDto { Id = Guid.NewGuid(), GameModeAddonContentId = content.Id };
var foodContentId = Guid.NewGuid();
var food = new GameModeAddonContentDto { Id = Guid.NewGuid(), AddonContentId = foodContentId, Name = "Aliment de test",
	Grouping = "Food", IconPath = "icons/food.png", PrimaryReference = "food.prefab" };
var foodEntity = new GameModeEntityDto { Id = Guid.NewGuid(), GameModeAddonContentId = food.Id, Label = "Aliment de test", Limit = 1 };
var foodId = DxrpMapping.EntityItemId( foodContentId );
GameModeDto Mode()
{
	var mode = new GameModeDto();
	mode.Contents.Add( content );
	mode.Equipments.Add( equipment );
	mode.Equipments.Add( new() { Id = Guid.NewGuid(), GameModeAddonContentId = Constants.HandsEquipmentId } );
	mode.Contents.Add( food );
	mode.Entities.Add( foodEntity );
	mode.MarketItems.Add( new() { Type = GameModeMarketItemType.Equipment, ReferenceId = equipment.Id, Cost = 5000, Quantity = 10 } );
	mode.MarketItems.Add( new() { Type = GameModeMarketItemType.Equipment, ReferenceId = equipment.Id, Cost = 700 } );
	return mode;
}
var prefab = new GameObject();
GameObject.Prefabs = _ => prefab;
var itemId = DxrpMapping.ItemId( contentId );
var bridge = new DxrpItemBridge( Scene.Current );
ItemType Find() => UnionItems.Find( itemId );

Check( "avant le mode de jeu : aucun objet DXRP", Find() == null );
Config.Current.GameMode = Mode();
bridge.Tick();
Check( "sans poids : refusé, rien d'inventé", Find() == null );
var report = ItemAdmin.WriteReport();
Check( "rapport : poids manquants signalés", report.WithoutWeight == 2 && report.Entries.Any( x => x.Id == itemId && x.Note.Contains( "poids" ) ) );
Check( "rapport : mains et entité incompatibles avec motif", report.Entries.Count( x => x.Source == "dxrp" && !x.Registered && x.Note != "" ) == 3
	&& report.Entries.Any( x => x.Id == foodId && x.Note.Contains( "entité" ) ) );
Check( "fichier de compléments généré avec l'objet", FileSystem.Data.Files[UnionItems.OverridesPath].Contains( itemId ) );
Check( "rapport écrit", FileSystem.Data.Files[ItemAdmin.ReportPath].Contains( itemId ) );

FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( new ItemOverrides { Items = new() { [itemId] = new ItemOverride { Weight = 1500 } } } );
InventoryComponent.ReloadCatalog( Scene.Current );
Check( "poids saisi : enregistré", Find() is { Weight: 1500, MaxStack: 1, Usable: true, BuyPrice: 700, IconPath: "icons/test.png" } );

FileSystem.Data.Files[UnionItems.OverridesPath] = "{ pas du json";
var broken = ItemAdmin.WriteReport();
Check( "fichier illisible : signalé et jamais écrasé", broken.Errors.Any( x => x.Contains( "illisible" ) ) && FileSystem.Data.Files[UnionItems.OverridesPath] == "{ pas du json" );
FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( new ItemOverrides { DefaultWeight = 1200 } );
InventoryComponent.ReloadCatalog( Scene.Current );
Check( "poids par défaut explicite appliqué", Find()?.Weight == 1200 );
Check( "le poids par défaut n'active aucune entité", UnionItems.Find( foodId ) == null );

// --- joueur
var go = new GameObject();
var player = go.Add( new Player() );
var inv = go.Add( new InventoryComponent { StartWithBackpack = false } );
var characterId = Guid.NewGuid();
inv.LoadCharacterInventory( characterId, true );
var dto = equipment;
int InInventory() => inv.View.Bag.Concat( inv.View.Hands ).Count( x => x?.Id == itemId );
int InDxrp() => player.Equipment.Count;
int Slot() => Array.FindIndex( inv.View.Bag, x => x?.Id == itemId );
void Use() => inv.Use( Slot(), itemId, InventoryArea.Pocket, inv.View.BagRevisions[Slot()] );

var held = player.GiveHost( dto );
var ammo = DxrpItemProvider.AmmoOf( held );
ammo.UpdateAmmoValues( 4, 11 );
var marketId = Guid.NewGuid();
held.MarketItemId = marketId;

held.CanDrop = false;
Check( "équipement de métier : non rangeable", inv.StoreHeldEquipment() == TransferResult.Unavailable && InInventory() == 0 && InDxrp() == 1 );
held.CanDrop = true;
player.Restricted = true;
Check( "joueur entravé : rangement refusé", inv.StoreHeldEquipment() == TransferResult.Unavailable );
player.Restricted = false;
var fuel = held.GameObject.Add( new FuelState { Fresh = false } );
Check( "état non sauvegardable : refusé", inv.StoreHeldEquipment() == TransferResult.Unavailable );
fuel.Fresh = true;
player.ThrowOnRemove = true;
Check( "retrait DXRP en panne : ajout annulé", inv.StoreHeldEquipment() == TransferResult.Unavailable && InInventory() == 0 && InDxrp() == 1 );
player.ThrowOnRemove = false;
FileSystem.Data.FailWrite = _ => true;
Check( "sauvegarde en panne : arme laissée en main", inv.StoreHeldEquipment() == TransferResult.Unavailable && InDxrp() == 1 && InInventory() == 0 );
FileSystem.Data.FailWrite = _ => false;

Check( "ranger l'arme", inv.StoreHeldEquipment() == TransferResult.Ok && InInventory() == 1 && InDxrp() == 0 );
Check( "seconde demande sans effet", inv.StoreHeldEquipment() == TransferResult.Unavailable && InInventory() == 1 );

player.IsDead = true;
Use();
Check( "mort : utilisation refusée, objet gardé", InInventory() == 1 && InDxrp() == 0 );
player.IsDead = false;
player.RefuseGive = true;
Use();
Check( "DXRP refuse le don : objet rendu et sauvegardé", InInventory() == 1 && InDxrp() == 0 );
InventoryPersistence.Read<CharacterInventoryData>( "characters", characterId, out var saved );
Check( "sauvegarde après refus : une seule arme", saved.Pocket.Count( x => x?.Id == itemId ) == 1 && saved.Pocket.First( x => x != null ).Data != null );
player.RefuseGive = false;

// --- déplacement et coffre
var chestGo = new GameObject();
var chest = chestGo.Add( new StorageComponent { PublicAccess = true, PersistenceKey = Guid.NewGuid().ToString() } );
chest.TestStart();
inv.Network.Owner = new Connection { IsHost = true };
Rpc.Caller = inv.Network.Owner;
RealTime.Now += 10;
inv.RequestOpen( chest );
int from = Array.FindIndex( chest.Content.Slots, x => x == null );
// Le propriétaire reçoit la vue par RPC ; le substitut l'exécute en local.
inv.Move( InventoryArea.Pocket, Slot(), InventoryArea.Chest, from, 1, itemId, inv.View.BagRevisions[Slot()], inv.View.ChestRevisions[from] );
RealTime.Now += 10;
Check( "vers le coffre", chest.Content.Slots[from]?.Type.Id == itemId && InInventory() == 0 );
inv.RequestMove( InventoryArea.Chest, from, InventoryArea.Pocket, 0, 1, itemId, 1, inv.View.ChestRevisions[from], inv.View.BagRevisions[0] );
Check( "retour du coffre, état conservé", InInventory() == 1 && chest.Content.Slots[from] == null );

// --- sol et ramassage
var dropSlot = Slot();
RealTime.Now += 10;
inv.RequestDrop( InventoryArea.Pocket, dropSlot, itemId, 2, inv.View.BagRevisions[dropSlot] );
var world = Scene.Current.GetAllComponents<WorldInventoryItem>().Single();
// Le sol du substitut est sous la ligne de vue : l’objet est replacé à hauteur visible.
world.WorldPosition = new Vector3( 60, 0, 0 );
Check( "au sol avec son état", InInventory() == 0 && world.ItemId == itemId && world.Data.Contains( marketId.ToString() ) );
RealTime.Now += 10;
inv.RequestPickup( world, 3, inv.View.Session );
Check( "ramassé une fois", InInventory() == 1 && world.Claimed );

// --- rechargement
inv.Network.Owner = null;
Check( "déchargement", inv.UnloadCharacterInventory().Succeeded );
Check( "rechargement", inv.LoadCharacterInventory( characterId ).Succeeded && InInventory() == 1 );

Use();
var restored = player.Equipment.Single();
var restoredAmmo = DxrpItemProvider.AmmoOf( restored );
Check( "arme rendue à DXRP, retirée de l'inventaire", InInventory() == 0 && InDxrp() == 1 );
Check( "munitions et article de boutique conservés", restoredAmmo.Ammo == 4 && restoredAmmo.ReserveAmmo == 11 && restored.MarketItemId == marketId );

// --- arme déjà possédée
Check( "don administrateur", inv.Give( itemId, 1 ) );
Use();
Check( "déjà en main : pas de recharge, objet gardé", InInventory() == 1 && restoredAmmo.Ammo == 4 );

// --- catalogue arrivé après le chargement
inv.UnloadCharacterInventory();
var loaded = Config.Current.GameMode;
Config.Current.GameMode = new GameModeDto();
bridge.Tick();
Check( "mode de jeu absent : objet conservé, inutilisable", inv.LoadCharacterInventory( characterId ).Succeeded && InInventory() == 1 && !inv.View.Bag[Slot()].Usable );
Config.Current.GameMode = loaded;
bridge.Tick();
Check( "mode de jeu arrivé : pile réactivée", inv.View.Bag[Slot()] is { Usable: true, Label: "Arme de test" } );

// --- interdictions déclarées par l'objet
var sealedItem = new ItemDefinition { Id = "sealed", Label = "Scellé", CanDrop = false, CanStore = false };
ResourceLibrary.Resources.Add( sealedItem );
ItemDefinition.ValidateCatalog();
inv.Network.Owner = new Connection { IsHost = true };
Rpc.Caller = inv.Network.Owner;
RealTime.Now += 10;
inv.Give( "sealed", 1 );
inv.RequestOpen( chest );
int s = Array.FindIndex( inv.View.Bag, x => x?.Id == "sealed" );
inv.RequestMove( InventoryArea.Pocket, s, InventoryArea.Chest, from, 1, "sealed", 4, inv.View.BagRevisions[s], inv.View.ChestRevisions[from] );
Check( "non stockable : coffre refusé", chest.Content.Slots[from] == null && inv.View.Bag[s]?.Id == "sealed" );
RealTime.Now += 10;
inv.RequestDrop( InventoryArea.Pocket, s, "sealed", 5, inv.View.BagRevisions[s] );
Check( "non jetable : dépôt refusé", inv.View.Bag[s]?.Id == "sealed" );
chest.Content.Add( Find(), 1 );
int w = Array.FindIndex( chest.Content.Slots, x => x != null );
RealTime.Now += 10;
inv.RequestOpen( chest );
inv.RequestMove( InventoryArea.Chest, w, InventoryArea.Pocket, s, 1, itemId, 6, inv.View.ChestRevisions[w], inv.View.BagRevisions[s] );
Check( "non stockable : échange vers coffre refusé", inv.View.Bag[s]?.Id == "sealed" && chest.Content.Slots[w]?.Type.Id == itemId );

// =================== entités neuves, règles DXRP, non-duplication ===================
var sent = new Connection { IsHost = true };
// Les conteneurs sont privés : lus par réflexion plutôt que d'élargir leur visibilité pour les tests.
Container Box( string name )
{
	var value = typeof( InventoryComponent ).GetProperty( name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance ).GetValue( inv );
	return value as Container ?? ((BackpackInstance)value).Content;
}
void Reset()
{
	// Vide tout ce que les sections précédentes ont laissé.
	foreach ( var w in Scene.Current.GetAllComponents<WorldInventoryItem>().ToList() ) w.GameObject.Destroy();
	foreach ( var c in new[] { Box( "Hands" ), Box( "Bag" ), Box( "Pack" ), chest.Content } )
		for ( int i = 0; i < c.Slots.Length; i++ ) c.Slots[i] = null;
	player.Equipment.Clear();
	player.CurrentEquipment = null;
	go.WorldPosition = default;
	inv.SaveCharacterInventory();
}
ItemType FoodType() => UnionItems.Find( foodId );
var sandwich = new ItemDefinition { Id = "sandwich", Label = "Sandwich", MaxStack = 10, Weight = 100 };
ResourceLibrary.Resources.Add( sandwich );
FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( new ItemOverrides
{ DefaultWeight = 1200, Items = new() { [foodId] = new ItemOverride { Weight = 300 } } } );
InventoryComponent.ReloadCatalog( Scene.Current );
inv.UnloadCharacterInventory();
inv.Network.Owner = sent;
Rpc.Caller = sent;
inv.LoadCharacterInventory( characterId );
Reset();
Check( "entité activée par son propre poids", FoodType() is { Weight: 300, Usable: true, IconPath: "icons/food.png", MaxStack: 1 } );

// Les demandes passent par le RPC : le temps avance pour ne pas heurter la limite de fréquence.
void UseAt( InventoryArea area, Container c, string id )
{
	RealTime.Now += 10;
	int i = Array.FindIndex( c.Slots, x => x?.Type.Id == id );
	inv.Use( i, id, area, c.Revision( i ) );
}
int Held( string id ) => new[] { Box( "Hands" ), Box( "Bag" ), Box( "Pack" ) }.Sum( c => c.Slots.Sum( s => s?.Type.Id == id ? s.Quantity : 0 ) );
List<WorldInventoryItem> World() => Scene.Current.GetAllComponents<WorldInventoryItem>().Where( w => !w.Claimed && !w.GameObject.IsDestroyed ).ToList();

inv.Give( foodId, 1 );
GameObject.Prefabs = _ => null;
UseAt( InventoryArea.Pocket, Box( "Bag" ), foodId );
Check( "prefab absent : entité gardée", Held( foodId ) == 1 && Entities.Spawned.Count == 0 );
GameObject.Prefabs = _ => prefab;
Entities.FailSpawn = true;
UseAt( InventoryArea.Pocket, Box( "Bag" ), foodId );
Check( "apparition en panne : entité gardée, copie détruite", Held( foodId ) == 1 && Entities.Spawned.All( e => !e.IsValid() ) );
Entities.FailSpawn = false;
UseAt( InventoryArea.Pocket, Box( "Bag" ), foodId );
Check( "entité utilisée : apparaît une fois, au nom du joueur", Held( foodId ) == 0
	&& Entities.Spawned.Count( e => e.IsValid() && e.GameObject.Spawned && e.Owner == player.SteamId ) == 1 );
inv.Give( foodId, 1 );
UseAt( InventoryArea.Pocket, Box( "Bag" ), foodId );
Check( "limite DXRP atteinte : refus, objet gardé", Held( foodId ) == 1 && Entities.Spawned.Count( e => e.IsValid() ) == 1 );

// --- erreurs DXRP survenant après l'action
Reset();
inv.Give( itemId, 1 );
player.ThrowAfterGive = true;
UseAt( InventoryArea.Pocket, Box( "Bag" ), itemId );
Check( "erreur après le don : pas de duplication", Held( itemId ) == 0 && player.Equipment.Count == 1 );
player.ThrowAfterGive = false;
player.ThrowAfterRemove = true;
Check( "erreur après le retrait : arme non perdue", inv.StoreHeldEquipment() == TransferResult.Ok && Held( itemId ) == 1 && player.Equipment.Count == 0 );
player.ThrowAfterRemove = false;

// --- mort et changement de métier : réglages de la poche DXRP
void Stock() { Reset(); inv.Give( itemId, 1 ); inv.Give( "sandwich", 2 ); inv.Give( foodId, 1 ); }
IGameEvents events = inv;
Stock();
Config.Current.Game.DropPocketsOnDeath = false;
events.OnPlayerKillHost( player );
Check( "mort, poche DXRP conservée : rien ne tombe", World().Count == 0 && Held( itemId ) == 1 );
Config.Current.Game.DropPocketsOnDeath = true;
player.Restricted = true;
events.OnPlayerKillHost( player );
Check( "mort en prison ou mini-jeu : rien ne tombe", World().Count == 0 );
player.Restricted = false;
events.OnPlayerKillHost( new GameObject().Add( new Player() ) );
Check( "mort d'un autre joueur : sans effet", World().Count == 0 );
player.DeathExitPositionHost = new Vector3( 500, 0, 0 );
player.IsDead = true;
events.OnPlayerKillHost( player );
Check( "mort : objets DXRP posés au lieu de la mort, objets Union gardés", Held( itemId ) == 0 && Held( foodId ) == 0 && Held( "sandwich" ) == 2
	&& World().Count == 2 && World().All( w => w.WorldPosition.x >= 500 ) );
Check( "retrait forcé : aucune expiration", World().All( w => w.LifetimeSeconds == 0 ) );
events.OnPlayerKillHost( player );
Check( "second événement de mort : aucune copie", World().Count == 2 );
player.IsDead = false;
player.DeathExitPositionHost = null;
Stock();
FileSystem.Data.FailWrite = _ => true;
events.OnPlayerKillHost( player );
Check( "mort, sauvegarde en panne : objets gardés, rien au sol", World().Count == 0 && Held( itemId ) == 1 );
FileSystem.Data.FailWrite = _ => false;
events.OnPlayerJobChangedHost( player, null, null );
Check( "changement de métier : objets DXRP posés", Held( itemId ) == 0 && World().Count == 2 );

// --- arrestation
Governance.Current = new GameObject().Add( new Governance() );
void Arrest() { Governance.Current.Prisoners[player.SteamId] = 60; player.Restricted = true; go.WorldPosition = new Vector3( 9000, 0, 0 ); bridge.Tick(); }
void Release() { Governance.Current.Prisoners.Clear(); player.Restricted = false; go.WorldPosition = default; bridge.Tick(); }
Stock();
player.Restricted = true;
bridge.Tick();
Check( "mini-jeu (entravé sans prison) : rien n'est retiré", World().Count == 0 && Held( itemId ) == 1 );
player.Restricted = false;
go.WorldPosition = new Vector3( 200, 0, 0 );
bridge.Tick();
Arrest();
Check( "arrestation : arme posée au lieu d'arrestation, pas en cellule", Held( itemId ) == 0 && World().Count == 1 && World()[0].WorldPosition.x is >= 200 and < 300 );
Check( "arrestation : poche (entité, sandwich) conservée", Held( foodId ) == 1 && Held( "sandwich" ) == 2 );
bridge.Tick();
Check( "toujours prisonnier : aucune copie", World().Count == 1 );

// --- prisonnier : aucune manipulation possible
var spot = World()[0];
go.WorldPosition = spot.WorldPosition;
int before = Held( "sandwich" );
int slotS = Array.FindIndex( Box( "Bag" ).Slots, x => x?.Type.Id == "sandwich" );
RealTime.Now += 10;
inv.RequestOpen( chest );
inv.Move( InventoryArea.Pocket, slotS, InventoryArea.Pocket, 5, 2, "sandwich", Box( "Bag" ).Revision( slotS ), Box( "Bag" ).Revision( 5 ) );
RealTime.Now += 10;
inv.Drop( InventoryArea.Pocket, slotS, "sandwich", Box( "Bag" ).Revision( slotS ) );
inv.Delete( slotS, "sandwich", InventoryArea.Pocket, Box( "Bag" ).Revision( slotS ) );
inv.Pickup( spot );
UseAt( InventoryArea.Pocket, Box( "Bag" ), foodId );
Check( "prisonnier : déplacer, jeter, supprimer, ramasser, utiliser refusés", Box( "Bag" ).Slots[slotS]?.Type.Id == "sandwich" && Held( "sandwich" ) == before
	&& Held( foodId ) == 1 && World().Count == 1 && inv.LastFeedback?.Outcome.Result == TransferResult.Unavailable );
Release();

player.Statuses.Add( Constants.StunStatus );
Stock();
player.Equipment.Clear();
int sand = Array.FindIndex( Box( "Bag" ).Slots, x => x?.Type.Id == "sandwich" );
RealTime.Now += 10;
inv.Drop( InventoryArea.Pocket, sand, "sandwich", Box( "Bag" ).Revision( sand ) );
player.CurrentEquipment = player.GiveHost( dto );
Check( "étourdi : ni dépôt ni rangement", World().Count == 0 && Held( "sandwich" ) == 2 && inv.StoreHeldEquipment() == TransferResult.Unavailable );
player.Statuses.Clear();

// --- réglage de conservation et reconnexion
Stock();
var keep = UnionItems.ReadOverrides( _ => { } );
keep.KeepEquipmentOnArrest = true;
FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( keep );
Arrest();
Check( "KeepEquipmentOnArrest : arme conservée", Held( itemId ) == 1 && World().Count == 0 );
Release();
keep.KeepEquipmentOnArrest = false;
FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( keep );
inv.GetType().GetField( "_wasPrisoner", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance ).SetValue( inv, null );
Arrest();
Check( "déjà prisonnier à la première observation : rien n'est retiré", Held( itemId ) == 1 && World().Count == 0 );
Release();

// --- touches
bridge.Tick();
Input.Held.Clear(); Input.Cleared.Clear();
bridge.Keys();
Check( "sans Alt : les touches DXRP ne sont pas touchées", InventoryComponent.HotbarModifier == "alt" && Input.Cleared.Count == 0 );
Input.Held.Add( "alt" );
bridge.Keys();
Check( "Alt maintenu : Slot1 à Slot5 retirés à DXRP", Input.Cleared.SetEquals( new[] { "Slot1", "Slot2", "Slot3", "Slot4", "Slot5" } ) );
Input.Held.Clear();

// --- rechargement du catalogue : ni perte ni blocage
Reset();
inv.Give( "sandwich", 10 );
chest.Content.Add( UnionItems.Find( "sandwich" ), 10 );
chest.SaveContent();
inv.SaveCharacterInventory();
sandwich.MaxStack = 3;
sandwich.Weight = 100000;
InventoryComponent.ReloadCatalog( Scene.Current );
Check( "maximum abaissé et poids augmenté : piles retypées, quantités intactes", Box( "Bag" ).Slots.First( s => s != null ) is { Quantity: 10, Type.MaxStack: 3, Type.Weight: 100000 }
	&& chest.Content.Slots.First( s => s != null ).Quantity == 10 );
var other = new ItemStack[Box( "Bag" ).Slots.Length];
Box( "Bag" ).Add( UnionItems.Find( "sandwich" ), 1 );
Check( "surcharge : aucun ajout possible, aucune pile rognée", Held( "sandwich" ) == 10 );
inv.SaveCharacterInventory();
inv.UnloadCharacterInventory();
Check( "surcharge : le personnage se recharge", inv.LoadCharacterInventory( characterId ).Succeeded && Held( "sandwich" ) == 10 );
chest.SaveContent();
var again = new GameObject().Add( new StorageComponent { PublicAccess = true, PersistenceKey = chest.PersistenceKey } );
chest.GameObject.Destroy();
again.TestStart();
Check( "surcharge : le coffre se recharge", again.PersistenceReady && again.Content.Slots.First( s => s != null ).Quantity == 10 );
chest = again;
sandwich.MaxStack = 10;
sandwich.Weight = 100;
InventoryComponent.ReloadCatalog( Scene.Current );

// --- la tolérance ne couvre pas une sauvegarde incohérente
var saved2 = InventorySaveCodec.Capture( chest.Content );
saved2.First( s => s != null ).Quantity = 999;
Check( "quantité non justifiée : toujours refusée au chargement",
	!InventorySaveCodec.TryRestore( saved2, chest.Content.Slots.Length, chest.MaxWeight, UnionItems.Find, out _, out _, true ) );

// --- suite aléatoire : le nombre total d'exemplaires ne change jamais
Reset();
Config.Current.Game.DropPocketsOnDeath = true;
inv.Give( itemId, 1 );
inv.Give( "sandwich", 8 );
int Total( string id ) => Held( id ) + chest.Content.Slots.Sum( s => s?.Type.Id == id ? s.Quantity : 0 )
	+ World().Where( w => w.ItemId == id ).Sum( w => w.Quantity )
	+ (id == itemId ? player.Equipment.Count : 0);
var random = new Random( 12345 );
string broken2 = null;
var done = new int[8];
var success = new Dictionary<string, int>();
// Ce qui serait relu après un redémarrage : personnage et coffre sur disque.
string DiskGap( string id )
{
	InventoryPersistence.Read<CharacterInventoryData>( "characters", characterId, out var me );
	InventoryPersistence.Read<ChestInventoryData>( "chests", Guid.Parse( chest.PersistenceKey ), out var box );
	int mine = me.Hands.Concat( me.Pocket ).Concat( me.Backpack ).Sum( s => s?.Id == id ? s.Quantity : 0 );
	int stored = box.Slots.Sum( s => s?.Id == id ? s.Quantity : 0 );
	int memory = chest.Content.Slots.Sum( s => s?.Type.Id == id ? s.Quantity : 0 );
	return mine == Held( id ) && stored == memory ? null : $"disque {mine}+{stored}, mémoire {Held( id )}+{memory}";
}
chest.SaveContent();
inv.SaveCharacterInventory();
for ( int step = 0; step < 6000 && broken2 == null; step++ )
{
	RealTime.Now += 10;
	FileSystem.Data.FailWrite = random.Next( 8 ) == 0 ? _ => true : _ => false;
	player.RefuseGive = random.Next( 6 ) == 0;
	player.ThrowOnRemove = random.Next( 6 ) == 0;
	player.ThrowAfterGive = random.Next( 6 ) == 0;
	player.ThrowAfterRemove = random.Next( 6 ) == 0;
	go.WorldPosition = default;
	inv.RequestOpen( chest );
	var areas = new[] { (InventoryArea.Hands, Box( "Hands" )), (InventoryArea.Pocket, Box( "Bag" )), (InventoryArea.Backpack, Box( "Pack" )), (InventoryArea.Chest, chest.Content) };
	var (fa, fc) = areas[random.Next( 4 )];
	var (ta, tc) = areas[random.Next( 4 )];
	var filled = Enumerable.Range( 0, fc.Slots.Length ).Where( i => fc.Slots[i] != null ).ToList();
	int from2 = filled.Count > 0 ? filled[random.Next( filled.Count )] : 0, to2 = random.Next( tc.Slots.Length );
	var stack = fc.Slots[from2];
	int op = random.Next( 8 );
	int heldBefore = Held( itemId ) + Held( "sandwich" ), worldBefore = World().Count, carried = player.Equipment.Count;
	int revisions = fc.CaptureRevisions().Sum() + tc.CaptureRevisions().Sum();
	switch ( op )
	{
		case 0 or 1 when stack != null:
			inv.Move( fa, from2, ta, to2, 1 + random.Next( stack.Quantity ), stack.Type.Id, fc.Revision( from2 ), tc.Revision( to2 ) ); break;
		case 2 when stack != null && fa != InventoryArea.Chest:
			inv.Drop( fa, from2, stack.Type.Id, fc.Revision( from2 ) ); break;
		case 3 when World().Count > 0:
			var pick = World()[random.Next( World().Count )];
			pick.WorldPosition = new Vector3( 60, 0, 0 );
			inv.Pickup( pick ); break;
		case 4 when stack?.Type.Id == itemId && fa != InventoryArea.Chest:
			inv.Use( from2, itemId, fa, fc.Revision( from2 ) ); break;
		case 5 when player.Equipment.Count > 0:
			player.CurrentEquipment = player.Equipment[0];
			inv.StoreHeldEquipment(); break;
		case 6 when random.Next( 4 ) == 0:
			events.OnPlayerKillHost( player ); break;
		case 7 when random.Next( 4 ) == 0:
			Arrest(); Release(); break;
		default: continue;
	}
	done[op]++;
	var effect = player.Equipment.Count > carried ? "équipé" : player.Equipment.Count < carried ? "rangé"
		: World().Count > worldBefore ? "posé" : World().Count < worldBefore ? "ramassé"
		: op <= 1 && fc.CaptureRevisions().Sum() + tc.CaptureRevisions().Sum() > revisions ? "déplacé" : null;
	if ( effect != null ) success[effect] = success.GetValueOrDefault( effect ) + 1;
	if ( Total( itemId ) != 1 || Total( "sandwich" ) != 8 )
		broken2 = $"pas {step}, opération {op} : arme={Total( itemId )} sandwich={Total( "sandwich" )}";
	else if ( (DiskGap( itemId ) ?? DiskGap( "sandwich" )) is { } gap )
		broken2 = $"pas {step}, opération {op} : {gap}";
}
FileSystem.Data.FailWrite = _ => false;
Console.WriteLine( $"     opérations tentées par type : {string.Join( "/", done )}" );
Console.WriteLine( $"     effets réels : {string.Join( ", ", success.Select( x => $"{x.Key} {x.Value}" ) )}" );
Check( $"6000 pas aléatoires avec pannes : aucune copie ni perte{(broken2 == null ? "" : " — " + broken2)}", broken2 == null && done.All( d => d > 20 )
	&& new[] { "équipé", "rangé", "posé", "ramassé", "déplacé" }.All( k => success.GetValueOrDefault( k ) >= 10 ) );

// --- registre items.json, scanner et bouton
player.IsDead = false; player.Restricted = false;
FileSystem.Data.Files.Remove( ItemAdmin.RegistryPath );
var custom = new ItemOverrides { DefaultWeight = 1000, Items = new() { [itemId] = new ItemOverride { DisplayName = "Mon pistolet", CanDrop = false } } };
FileSystem.Data.Files[UnionItems.OverridesPath] = Json.Serialize( custom );
var scan1 = ItemAdmin.Scan();
var written = FileSystem.Data.Files[ItemAdmin.RegistryPath];
var registry = Json.Deserialize<ItemRegistryDocument>( written );
Check( "premier scan : objet DXRP inscrit", scan1.Error == null && scan1.Added > 0 && registry.Items[itemId].Source == "dxrp" );
Check( "libellé technique conservé, nom affiché personnalisé", registry.Items[itemId].Label != "Mon pistolet" && UnionItems.Find( itemId ).Label == "Mon pistolet" );
Check( "interdiction de jeter appliquée", !UnionItems.Find( itemId ).CanDrop );
FileSystem.Data.FailWrite = path => path == ItemAdmin.RegistryPath;
var scan2 = ItemAdmin.Scan();
FileSystem.Data.FailWrite = _ => false;
Check( "second scan identique : aucune écriture", scan2.Added == 0 && scan2.Known == scan1.Added && FileSystem.Data.Files[ItemAdmin.RegistryPath] == written );
registry.Items["addon:absent"] = new() { Source = "addon", SourceId = "absent", Label = "Absent" };
registry.Items.Remove( itemId );
FileSystem.Data.Files[ItemAdmin.RegistryPath] = Json.Serialize( registry );
var scan3 = ItemAdmin.Scan();
var after = Json.Deserialize<ItemRegistryDocument>( FileSystem.Data.Files[ItemAdmin.RegistryPath] );
Check( "nouvel objet ajouté, objet absent conservé", scan3.Added == 1 && after.Items.ContainsKey( "addon:absent" ) && after.Items.ContainsKey( itemId ) );
foreach ( var bad in new[] { "{ pas du json", "{\"Version\":2,\"Items\":{}}", "null" } )
{
	FileSystem.Data.Files[ItemAdmin.RegistryPath] = bad;
	Check( $"registre refusé et intact : {bad}", ItemAdmin.Scan().Error != null && FileSystem.Data.Files[ItemAdmin.RegistryPath] == bad );
}
var given = player.GiveHost( dto );
player.CurrentEquipment = given;
Check( "arme donnée par le serveur : proposée au rangement", InventoryComponent.HeldEquipmentLabel( inv ) != null );
given.CanDrop = false;
Check( "équipement de métier : pas de bouton", InventoryComponent.HeldEquipmentLabel( inv ) == null );
given.CanDrop = true;
player.IsDead = true;
Check( "joueur mort : pas de bouton", InventoryComponent.HeldEquipmentLabel( inv ) == null );
player.IsDead = false;

return failed;
