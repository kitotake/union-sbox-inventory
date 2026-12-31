using Sandbox;
using UnionInventory;

int failed = 0;
void Check( string name, bool ok ) { Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} {name}" ); if ( !ok ) failed++; }

var water = new ItemDefinition { Id = "water", Label = "Eau", Usable = true, Weight = 100 };
ResourceLibrary.Resources.Add( water );
ResourceLibrary.Resources.Add( new ItemDefinition { Id = "bound", Label = "Lié", CanDrop = false, Weight = 100 } );
var disk = FileSystem.Data;
void Break() => disk.FailWrite = _ => true;
void Repair() => disk.FailWrite = _ => false;

InventoryComponent Spawn( bool require = true )
{
	var c = new GameObject().Add( new InventoryComponent { RequireCharacter = require, StartWithBackpack = false } );
	return c;
}
// Personnage chargé avec 5 eaux en poche ; les précédents sont retirés de la scène.
InventoryComponent Player( out Guid id )
{
	foreach ( var go in GameObject.Created.ToArray() ) go.Destroy();
	GameObject.Created.Clear();
	Repair();
	id = Guid.NewGuid();
	var c = Spawn();
	c.LoadCharacterInventory( id, true );
	c.Give( "water", 5 );
	return c;
}
int Memory( InventoryComponent c, InventoryArea area = InventoryArea.Pocket )
{
	var slots = area == InventoryArea.Pocket ? c.View.Bag : area == InventoryArea.Chest ? c.View.Chest : c.View.Hands;
	return slots.Sum( s => s?.Quantity ?? 0 );
}
int Saved( Guid id )
{
	InventoryPersistence.Read<CharacterInventoryData>( "characters", id, out var d );
	return d.Pocket.Sum( s => s?.Quantity ?? 0 );
}

// --- chargement obligatoire
var fresh = Spawn();
Check( "sans personnage : don refusé", !fresh.Give( "water", 1 ) );
fresh.TestStart();
fresh.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 1, "water" );
Check( "sans personnage : action fermée", fresh.LastFeedback.Outcome.Result == TransferResult.Closed );

// --- rollbacks
var p = Player( out var pid );
Break();
Check( "don : échec signalé et annulé", !p.Give( "water", 2 ) && Memory( p ) == 5 );
p.Delete( 0, "water", InventoryArea.Pocket );
Check( "suppression annulée", p.LastFeedback.Outcome.Result == TransferResult.Unavailable && Memory( p ) == 5 );
int used = 0;
p.ItemUsed += ( _, _ ) => used++;
p.Use( 0, "water", InventoryArea.Pocket );
Check( "consommation annulée, effet non appliqué", used == 0 && Memory( p ) == 5 );
p.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 5, "water" );
Check( "déplacement annulé", Memory( p ) == 5 && Memory( p, InventoryArea.Hands ) == 0 );
int before = GameObject.Created.Count;
p.Drop( InventoryArea.Pocket, 0, "water" );
Check( "dépôt annulé, aucun objet dans le monde", Memory( p ) == 5 && GameObject.Created.Skip( before ).All( x => x.IsDestroyed ) );
var world = new GameObject().Add( new WorldInventoryItem() );
world.Initialize( "water", 3, 0 );
p.Pickup( world );
Check( "ramassage annulé, objet conservé", Memory( p ) == 5 && !world.Claimed && !world.GameObject.IsDestroyed );
Check( "disque intact après les pannes", Saved( pid ) == 5 );
Repair();
TraceBuilder.Obstacle = new GameObject();
p.Pickup( world );
Check( "ramassage derrière un obstacle refusé", !world.GameObject.IsDestroyed );
TraceBuilder.Obstacle = null;
p.Pickup( world );
Check( "ramassage normal", world.GameObject.IsDestroyed && Saved( pid ) == 8 );
p.Use( 0, "water", InventoryArea.Pocket );
Check( "consommation normale", used == 1 && Saved( pid ) == 7 );
p.Drop( InventoryArea.Pocket, 0, "water" );
Check( "dépôt normal", Saved( pid ) == 0 && GameObject.Created.Any( x => !x.IsDestroyed && x.Enabled && x.GetComponent<WorldInventoryItem>() is { Quantity: 7 } ) );

// --- suppression d'un objet non jetable
p = Player( out pid );
p.Give( "bound", 1 );
int boundSlot = Array.FindIndex( p.View.Bag, s => s?.Id == "bound" );
p.Delete( boundSlot, "bound", InventoryArea.Pocket );
Check( "suppression d'un objet non jetable refusée", p.LastFeedback.Outcome.Result == TransferResult.Unavailable && Memory( p ) == 6 );

// --- ramassage émis avant un changement de personnage
p = Player( out pid );
var late = new GameObject().Add( new WorldInventoryItem() );
late.Initialize( "water", 3, 0 );
int pickupSession = p.View.Session;
p.SwitchCharacter( Guid.NewGuid(), true );
p.RequestPickup( late, 90, pickupSession );
Check( "ramassage d'une ancienne session refusé", !late.GameObject.IsDestroyed && Memory( p ) == 0 && p.LastFeedback.Outcome.Result == TransferResult.Changed );
p.RequestPickup( late, 91, p.View.Session );
Check( "ramassage de la session courante accepté", late.GameObject.IsDestroyed && Memory( p ) == 3 );

// --- objet natif
// Remplace le fournisseur natif par un faux qui expose un seul prefab.
UnionItems.Unregister( SandboxItemProvider.Id );
UnionItems.Register( new Fake() );
p = Player( out pid );
var native = new GameObject { PrefabInstanceSource = "a.prefab" };
var nativeItem = native.Add( new BaseInventoryItem() );
var bridge = new GameObject().Add( new UnionNativePickup() );
Break();
Check( "objet natif : conservé si la sauvegarde échoue", p.TakeNativeItem( nativeItem, bridge ) == TransferResult.Unavailable && !native.IsDestroyed );
Repair();
Check( "objet natif : ramassé une seule fois", p.TakeNativeItem( nativeItem, bridge ) == TransferResult.Ok && native.IsDestroyed
	&& p.TakeNativeItem( nativeItem, bridge ) == TransferResult.Unavailable );

// --- coffres
StorageComponent Chest( out Guid key, bool open = true )
{
	key = Guid.NewGuid();
	var c = new GameObject().Add( new StorageComponent { PersistenceKey = key.ToString(), PublicAccess = open } );
	c.TestStart();
	return c;
}
p = Player( out pid );
p.Network.Owner = new Connection { IsHost = true }; // joueur hôte : la vue renvoyée est acceptée
Rpc.Caller = p.Network.Owner;
var locked = Chest( out _, false );
p.RequestOpen( locked );
Check( "coffre refusé par défaut", p.View.Chest == null );
locked.CanAccess = _ => throw new Exception( "bug gamemode" );
p.RequestOpen( locked );
Check( "règle d'accès en erreur : refus", p.View.Chest == null );
var chest = Chest( out var chestId );
p.RequestOpen( chest );
Break();
p.Move( InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 5, "water" );
Check( "coffre : panne avant journal, rien ne bouge", Memory( p ) == 5 && Memory( p, InventoryArea.Chest ) == 0 );
Repair();
// Journal écrit, application impossible : l'opération est validée et sera rejouée.
disk.FailWrite = path => !path.EndsWith( "pending.json" );
p.Move( InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 5, "water" );
Check( "coffre : journal durable = opération validée", p.LastFeedback.Outcome.Succeeded && Memory( p, InventoryArea.Chest ) == 5 );
Repair();
InventoryPersistence.Read<ChestInventoryData>( "chests", chestId, out var stored );
Check( "coffre : rejeu cohérent, sans duplication", stored.Slots[0].Quantity == 5 && Saved( pid ) == 0 );
chest.CanAccess = _ => false;
p.Move( InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 5, "water" );
Check( "permission retirée après ouverture", p.LastFeedback.Outcome.Result == TransferResult.Closed );

disk.Files["union-inventory/pending.json"] = "{ écriture coupée";
Check( "journal tronqué écarté sans blocage", InventoryPersistence.Read<CharacterInventoryData>( "characters", pid, out _ ).Succeeded
	&& disk.Files.Keys.Any( k => k.EndsWith( ".corrupt" ) ) );
Rpc.Caller = null;

// --- chargement
var kit = Player( out var kid );
var again = Spawn();
again.StarterHands = new[] { water };
Check( "même personnage refusé sur un second joueur", !again.LoadCharacterInventory( kid ).Succeeded );
kit.GameObject.Destroy();
again.LoadCharacterInventory( kid );
again.TestStart();
Check( "OnStart après chargement : pas de kit en double", Memory( again, InventoryArea.Hands ) == 0 && Memory( again ) == 5 );

// --- économie et sacs
var bank = new Bank();
InventoryComponent.Economy = bank;
var anonymous = Spawn( false );
Check( "achat sans personnage refusé, sans débit", anonymous.PurchaseBackpack( "basic" ) == TransferResult.Unavailable && bank.Balance == 0 );
p = Player( out pid );
p.BuyBackpack( "basic" );
Check( "achat client sans règle boutique refusé", bank.Balance == 0 && p.LastFeedback.Outcome.Result == TransferResult.Unavailable );
Break();
Check( "achat : trace impossible à écrire, aucun débit", p.PurchaseBackpack( "basic" ) == TransferResult.Unavailable && bank.Balance == 0 && bank.Refunds == 0 );
disk.FailWrite = path => path.Contains( "/characters/" );
Check( "achat non sauvegardé remboursé", p.PurchaseBackpack( "basic" ) == TransferResult.Unavailable && bank.Balance == 0 && bank.Refunds == 1 );
Repair();
Check( "achat normal", p.PurchaseBackpack( "basic" ) == TransferResult.Ok && bank.Balance == -1000 );
Break();
Check( "retrait de sac annulé", !p.SetBackpackEquipped( false ) );
Check( "perte de sac annulée", p.LoseBackpack() == null );
Repair();
Check( "sac toujours présent", p.LoseBackpack() != null );

// --- changement de personnage
p = Player( out var first );
var second = Guid.NewGuid();
var staleRevision = p.View.BagRevisions[0];
Break();
Check( "changement : sauvegarde impossible, ancien conservé", !p.SwitchCharacter( second, true ).Succeeded && p.PersistentCharacterId == first && Memory( p ) == 5 );
Repair();
Check( "changement sans déconnexion", p.SwitchCharacter( second, true ).Succeeded && p.PersistentCharacterId == second && Memory( p ) == 0 );
p.Give( "water", 2 );
Check( "révisions croissantes entre personnages", p.View.BagRevisions[0] > staleRevision );
Check( "retour : données indépendantes", p.SwitchCharacter( first ).Succeeded && Memory( p ) == 5 && Saved( second ) == 2 );
p.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 5, "water", staleRevision, -1 );
Check( "révision périmée refusée", p.LastFeedback.Outcome.Result == TransferResult.Changed );
var holder = Spawn(); holder.LoadCharacterInventory( second );
Check( "personnage occupé : refus sans décharger", !p.SwitchCharacter( second ).Succeeded && p.PersistentCharacterId == first );
Check( "déchargement : inventaire fermé", p.UnloadCharacterInventory().Succeeded && !p.Give( "water", 1 ) && Memory( p ) == 0 );

// --- achat interrompu
void Interrupted( Guid character, Guid operation ) => InventoryPersistence.Write( "purchases", character,
	new PendingPurchase { Operation = operation, TierId = "improved", Price = 8000 } );
InventoryComponent Restart( Guid character )
{
	foreach ( var go in GameObject.Created.ToArray() ) go.Destroy();
	var c = Spawn(); c.LoadCharacterInventory( character ); return c;
}
var ledger = new Bank(); InventoryComponent.Economy = ledger;
p = Player( out pid );
var op = Guid.NewGuid(); ledger.TryCharge( op, pid, 0, 8000 ); Interrupted( pid, op );
p = Restart( pid );
Check( "reprise sans état de débit : remboursement", ledger.Balance == 0 && ledger.Refunds == 1 && p.ResolvePendingPurchase() && ledger.Refunds == 1 );
var status = new StatusBank(); InventoryComponent.Economy = status;
p = Player( out pid );
op = Guid.NewGuid(); status.TryCharge( op, pid, 0, 8000 ); Interrupted( pid, op );
p = Restart( pid );
Check( "reprise avec état de débit : livraison unique", p.View.Backpack?.Length == 12 && status.Balance == -8000 && status.Refunds == 0 );
Check( "achat déjà livré refusé sans second débit", p.PurchaseBackpack( "improved" ) == TransferResult.Unavailable && status.Balance == -8000 );
Interrupted( pid, op );
p = Restart( pid );
Check( "trace restée après livraison : rien à rejouer", p.ResolvePendingPurchase() && status.Balance == -8000 && status.Refunds == 0 );
var refusing = new Bank { FailRefund = true }; InventoryComponent.Economy = refusing;
op = Guid.NewGuid(); refusing.TryCharge( op, pid, 0, 8000 ); Interrupted( pid, op );
Check( "remboursement impossible : achats bloqués", p.PurchaseBackpack( "premium" ) == TransferResult.Unavailable && refusing.Balance == -8000 );
refusing.FailRefund = false;
Check( "remboursement repris ensuite", p.ResolvePendingPurchase() && refusing.Refunds == 1 && refusing.Balance == 0 );

// --- perte et restitution
var lost = p.LoseBackpack();
Check( "perte puis restitution", lost != null && p.RestoreBackpack( "improved", lost ) == TransferResult.Ok && p.View.Backpack.Length == 12 );
Check( "double restitution refusée", p.RestoreBackpack( "improved", lost ) == TransferResult.Unavailable );

// --- configuration des sacs
var bad = new GameObject().Add( new InventoryComponent { StartWithBackpack = false, BackpackTiers = new() { new() { Id = "x" } } } );
var badId = Guid.NewGuid();
Check( "configuration sans 'basic' : chargement sûr", bad.LoadCharacterInventory( badId, true ).Succeeded );
Check( "configuration invalide : aucun débit", bad.PurchaseBackpack( "basic" ) == TransferResult.Unavailable && refusing.Balance == 0 );

// --- deux joueurs, un coffre
var a = Player( out _ );
var b = Spawn(); b.LoadCharacterInventory( Guid.NewGuid(), true );
a.Network.Owner = new Connection { IsHost = true }; b.Network.Owner = new Connection { IsHost = true };
var shared = Chest( out _ );
Rpc.Caller = a.Network.Owner; a.RequestOpen( shared );
a.Move( InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 5, "water" );
Rpc.Caller = b.Network.Owner; b.RequestOpen( shared );
var seen = b.View.ChestRevisions[0];
Rpc.Caller = a.Network.Owner; a.Move( InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 5, "water" );
Rpc.Caller = b.Network.Owner; b.Move( InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 5, "water", seen, -1 );
Check( "coffre partagé : une seule prise", Memory( a ) == 5 && Memory( b ) == 0 );
b.RequestMove( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 1, "water" );
Check( "RPC sans révision refusé", b.LastFeedback.Outcome.Result == TransferResult.Changed );
Rpc.Caller = null;

// --- objet natif demandé deux fois avant destruction effective
p = Player( out pid );
var twice = new GameObject { PrefabInstanceSource = "a.prefab" };
var lockedGo = new GameObject { PrefabInstanceSource = "a.prefab" };
var lockedItem = lockedGo.Add( new BaseInventoryItem { CanBeDropped = false } );
Check( "objet natif non déposable : refusé au ramassage", p.TakeNativeItem( lockedItem, bridge ) == TransferResult.Unavailable
	&& lockedGo.Enabled && !lockedGo.IsDestroyed );
var twiceItem = twice.Add( new BaseInventoryItem() );
p.TakeNativeItem( twiceItem, bridge );
Check( "objet natif désactivé dès le ramassage", !twice.Enabled );

// --- demandes émises avant un changement ou un rechargement
var till = new Bank(); InventoryComponent.Economy = till;
InventoryComponent.CanPurchaseBackpack = ( _, _ ) => true;
p = Player( out var oldId );
var oldSession = p.View.Session;
p.SwitchCharacter( Guid.NewGuid(), true );
p.RequestBuyBackpack( "basic", 1, oldSession );
Check( "achat d'avant le changement : aucun débit", till.Balance == 0 && p.LastFeedback.Outcome.Result == TransferResult.Changed );
p.RequestBuyBackpack( "basic", 2 );
Check( "achat sans session : aucun débit", till.Balance == 0 );
p.RequestBuyBackpack( "basic", 3, p.View.Session );
Check( "achat à jour accepté", till.Balance == -1000 && p.View.BackpackEquipped );
var equipSession = p.View.Session;
p.SwitchCharacter( oldId );
p.SetBackpackOwned( true );
p.RequestBackpackEquipped( true, 4, equipSession );
Check( "équipement d'avant le changement refusé", !p.View.BackpackEquipped );
p.RequestBackpackEquipped( true, 5, p.View.Session );
Check( "équipement à jour accepté", p.View.BackpackEquipped );
p = Player( out var reloadId );
var (session, revision, handRevision) = (p.View.Session, p.View.BagRevisions[0], p.View.HandsRevisions[0]);
p.LoadCharacterInventory( reloadId );
Check( "rechargement : session et révisions avancent", p.View.Session > session && p.View.BagRevisions[0] > revision );
p.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 5, "water", revision, handRevision );
Check( "rechargement : ancienne demande refusée", p.LastFeedback.Outcome.Result == TransferResult.Changed && Memory( p ) == 5 );

// --- deux dépôts de la même case
p = Player( out pid );
var seenRevision = p.View.BagRevisions[0];
var existing = GameObject.Created.Count;
p.Drop( InventoryArea.Pocket, 0, "water", seenRevision );
p.Drop( InventoryArea.Pocket, 0, "water", seenRevision );
Check( "double dépôt : un seul objet au sol, inventaire vidé", Saved( pid ) == 0 && Memory( p ) == 0
	&& GameObject.Created.Skip( existing ).Count( x => !x.IsDestroyed && x.GetComponent<WorldInventoryItem>() != null ) == 1 );

Console.WriteLine( $"{failed} échec(s)" );
return failed;

sealed class Fake : IInventoryItemProvider
{
	public string ProviderId => SandboxItemProvider.Id;
	public IEnumerable<ItemType> GetItems( Action<string> report ) => new[] { new ItemType( "a.prefab", "Natif", 1, 100 ) };
}
class Bank : IInventoryEconomy
{
	public int Balance, Refunds;
	public bool FailRefund;
	protected readonly Dictionary<Guid, int> Charged = new();
	public bool TryCharge( Guid operation, Guid character, long connection, int amount )
	{
		if ( Charged.TryAdd( operation, amount ) ) Balance -= amount;
		return true;
	}
	// Idempotent : sans effet si l'opération n'a pas été débitée.
	public void Refund( Guid operation, Guid character, long connection, int amount )
	{
		if ( FailRefund ) throw new InvalidOperationException( "économie indisponible" );
		if ( Charged.Remove( operation, out var paid ) ) { Balance += paid; Refunds++; }
	}
}
sealed class StatusBank : Bank, IInventoryEconomyStatus
{
	public bool WasCharged( Guid operation ) => Charged.ContainsKey( operation );
}
