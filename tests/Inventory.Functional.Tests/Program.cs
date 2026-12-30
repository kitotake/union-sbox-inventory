using System.Diagnostics;
using Sandbox;
using UnionInventory;

var testId = Guid.Parse( "030a77b7-bb99-4f20-9b87-1ae43ba3bf51" );
var chestId = Guid.Parse( "83d53dcc-a318-436c-b92b-a62bd856b1c9" );
if ( args.Length == 2 && args[0] == "--read-disk" )
{
	FileSystem.Data = new TestFileSystem( args[1] );
	var result = InventoryPersistence.Read<CharacterInventoryData>( "characters", testId, out var saved );
	return result.Succeeded && saved.SelectedHand == 4 && saved.Pocket[0].Quantity == 3 ? 0 : 1;
}

var water = new ItemType( "water", "Eau", 10, 500 );
int failures = 0;
void Check( string name, bool condition )
{
	Console.WriteLine( $"{(condition ? "OK" : "FAIL")} {name}" );
	if ( !condition ) failures++;
}

if ( args.Contains( "--benchmark" ) )
{
	foreach ( int size in new[] { 6, 24, 200 } )
	{
		var left = new Container( size, 1000000 );
		var right = new Container( size, 1000000 );
		left.Add( water, 10 );
		for ( int i = 0; i < 1000; i++ )
		{
			TransferService.Move( left, 0, right, 0, 10, water.Id );
			TransferService.Move( right, 0, left, 0, 10, water.Id );
		}
		var timer = Stopwatch.StartNew();
		for ( int i = 0; i < 100000; i++ )
		{
			TransferService.Move( left, 0, right, 0, 10, water.Id );
			TransferService.Move( right, 0, left, 0, 10, water.Id );
		}
		timer.Stop();
		Console.WriteLine( $"{size} cases, 200000 transferts : {timer.Elapsed.TotalMilliseconds:F1} ms" );
	}
	return 0;
}

var a = new Container( 9, 10000 );
var b = new Container( 6, 10000 );
var c = new Container( 6, 10000 );
Check( "capacités distinctes", a.Slots.Length + b.Slots.Length == 15 && c.Slots.Length == 6 );
Check( "ajout", a.Add( water, 8 ) );
Check( "séparation", TransferService.Move( a, 0, b, 0, 3, water.Id ) == TransferResult.Ok
	&& a.Slots[0].Quantity == 5 && b.Slots[0].Quantity == 3 );
Check( "fusion", TransferService.Move( b, 0, a, 0, 3, water.Id ) == TransferResult.Ok
	&& a.Slots[0].Quantity == 8 && b.Slots[0] == null );
Check( "case invalide", TransferService.Move( a, 0, c, 99, 1, water.Id ) == TransferResult.InvalidSlot );
Check( "quantité invalide", TransferService.Move( a, 0, c, 0, 0, water.Id ) == TransferResult.InvalidQuantity );
var light = new Container( 1, 100 );
Check( "poids refusé sans mutation", TransferService.Move( a, 0, light, 0, 1, water.Id ) == TransferResult.TooHeavy
	&& a.Slots[0].Quantity == 8 && light.Slots[0] == null );

var target = new Container( 1, 10000 );
target.Add( water, 7 );
int sourceRevision = a.Revision( 0 ), targetRevision = target.Revision( 0 );
var partial = TransferService.MoveDetailed( a, 0, target, 0, 8, water.Id );
Check( "fusion partielle et révisions", partial.Result == TransferResult.Partial && partial.Moved == 3 &&
	a.Slots[0].Quantity == 5 && target.Slots[0].Quantity == 10 && a.Revision( 0 ) > sourceRevision && target.Revision( 0 ) > targetRevision );
var before = a.Revision( 0 );
Check( "échec sans changement de révision", TransferService.Move( a, 0, target, 0, 2, water.Id ) == TransferResult.StackFull && a.Revision( 0 ) == before );
var byWeight = new Container( 2, 1000 );
var weighted = TransferService.MoveDetailed( a, 0, byWeight, 0, 5, water.Id );
Check( "fusion limitée par poids", weighted.Result == TransferResult.Partial && weighted.Moved == 2 && a.Slots[0].Quantity == 3 && byWeight.Weight == 1000 );
var other = new ItemType( "other", "Autre", 1, 100 );
var swap = new Container( 1, 10000 );
swap.Add( other, 1 );
Check( "échange", TransferService.Move( a, 0, swap, 0, 3, water.Id ) == TransferResult.Ok && a.Slots[0].Type.Id == other.Id && swap.Slots[0].Quantity == 3 );
var noSplit = new ItemType( "whole", "Entier", 5, 500, CanSplit: false );
var whole = new Container( 1, 10000 );
whole.Add( noSplit, 4 );
Check( "séparation interdite", TransferService.Move( whole, 0, light, 0, 1, noSplit.Id ) == TransferResult.InvalidQuantity && whole.Slots[0].Quantity == 4 );
var full = new Container( 1, 10000 );
full.Add( other, 1 );
Check( "ramassage dans un autre stockage", TransferService.FindDestination( water, 1, out var found, full, c, null ) == TransferResult.Ok && found == c );
Check( "aucune destination", TransferService.FindDestination( water, 1, out found, full, light ) == TransferResult.TooHeavy && found == null );

var errors = new List<string>();
var catalog = ItemCatalog.Build( new[] { water, other, other, new ItemType( "bad", "", 0, -1 ), new ItemType( "", "Sans id", 1, 0 ) }, errors.Add );
Check( "catalogue exclut doublons et données invalides", catalog.Count == 1 && catalog.ContainsKey( water.Id ) && errors.Count == 3 );
var captured = InventorySaveCodec.Capture( swap );
Check( "restauration exacte", InventorySaveCodec.TryRestore( captured, 1, 10000, id => id == water.Id ? water : null, out var restored, out _ ) && restored.Slots[0].Quantity == 3 );
captured[0].Quantity = 11;
Check( "restauration invalide refusée", !InventorySaveCodec.TryRestore( captured, 1, 10000, _ => water, out restored, out _ ) && restored == null );
Check( "poids restauré contrôlé", !InventorySaveCodec.TryRestore( InventorySaveCodec.Capture( swap ), 1, 100, _ => water, out _, out _ ) );

// Vérification de conservation sur des déplacements, échanges et échecs variés.
var random = new Random( 1923 );
var containers = new[] { new Container( 9, 30000 ), new Container( 6, 30000 ), new Container( 6, 30000 ) };
containers[0].Add( water, 35 ); containers[1].Add( other, 4 );
bool conserved = true;
for ( int i = 0; i < 20000; i++ )
{
	var from = containers[random.Next( 3 )]; var to = containers[random.Next( 3 )];
	int x = random.Next( from.Slots.Length ), y = random.Next( to.Slots.Length );
	var stack = from.Slots[x];
	if ( stack != null ) TransferService.MoveDetailed( from, x, to, y, random.Next( 0, stack.Quantity + 2 ), stack.Type.Id );
	var stacks = containers.SelectMany( box => box.Slots ).Where( s => s != null ).ToArray();
	conserved &= stacks.Where( s => s.Type.Id == water.Id ).Sum( s => s.Quantity ) == 35 &&
		stacks.Where( s => s.Type.Id == other.Id ).Sum( s => s.Quantity ) == 4 &&
		stacks.All( s => s.Quantity > 0 && s.Quantity <= s.Type.MaxStack ) && containers.All( box => box.Weight <= box.MaxWeight );
}
Check( "conservation sur 20000 opérations", conserved );

var root = Path.Combine( Path.GetTempPath(), "union-inventory-test-" + Guid.NewGuid().ToString( "N" ) );
try
{
	Directory.CreateDirectory( root );
	FileSystem.Data = new TestFileSystem( root );
	var character = new CharacterInventoryData { Version = 1, SelectedHand = 4, Pocket = new[] { new SavedStack { Id = water.Id, Quantity = 3 } } };
	var chest = new ChestInventoryData { Version = 1, Slots = new[] { new SavedStack { Id = other.Id, Quantity = 1 } } };
	Check( "sauvegarde conjointe", InventoryPersistence.WriteTransfer( testId, character, chestId, chest ).Succeeded );
	Check( "lecture coffre sur disque", InventoryPersistence.Read<ChestInventoryData>( "chests", chestId, out var readChest ).Succeeded && readChest.Slots[0].Id == other.Id );
	var start = new ProcessStartInfo( Environment.ProcessPath ) { UseShellExecute = false };
	if ( Path.GetFileNameWithoutExtension( Environment.ProcessPath ).Equals( "dotnet", StringComparison.OrdinalIgnoreCase ) )
		start.ArgumentList.Add( typeof( ItemCatalog ).Assembly.Location );
	start.ArgumentList.Add( "--read-disk" ); start.ArgumentList.Add( root );
	using var child = Process.Start( start ); child.WaitForExit();
	Check( "lecture après démarrage d'un autre processus", child.ExitCode == 0 );
	var batch = new InventoryPersistence.PendingBatch { Entries = new[] {
		new InventoryPersistence.PendingWrite { Kind = "characters", Id = testId, JsonData = Json.Serialize( character ) },
		new InventoryPersistence.PendingWrite { Kind = "chests", Id = chestId, JsonData = Json.Serialize( chest ) } } };
	FileSystem.Data.WriteAllText( "union-inventory/pending.json", Json.Serialize( batch ) );
	Check( "reprise du journal", InventoryPersistence.Read<CharacterInventoryData>( "characters", testId, out _ ).Succeeded && !FileSystem.Data.FileExists( "union-inventory/pending.json" ) );
	var path = $"union-inventory/characters/{testId:N}";
	FileSystem.Data.WriteAllText( path + ".0", "écriture interrompue" );
	Check( "repli sur une copie valide", InventoryPersistence.Read<CharacterInventoryData>( "characters", testId, out _ ).Succeeded );
}
finally { if ( Directory.Exists( root ) ) Directory.Delete( root, true ); }
return failures;
