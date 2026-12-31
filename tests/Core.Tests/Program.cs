using System;
using System.Linq;
using UnionInventory;

int failed = 0;
void Check( string name, bool ok ) { Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} {name}" ); if ( !ok ) failed++; }
int Count( Container c ) => c.Slots.Sum( s => s?.Quantity ?? 0 );

var water = new ItemType( "water", "Eau", 10, 100 );
var brick = new ItemType( "brick", "Brique", 5, 1000 );

var chest = new Container( 4, 50000 );
var a = new Container( 4, 50000 );
var b = new Container( 4, 50000 );
chest.Add( water, 8 );
Check( "joueur A prend la pile", TransferService.Move( chest, 0, a, 0, 8, "water" ) == TransferResult.Ok );
Check( "joueur B arrive trop tard", TransferService.Move( chest, 0, b, 0, 8, "water" ) == TransferResult.Changed && Count( a ) == 8 && Count( b ) == 0 );
Check( "requête répétée sans effet", TransferService.Move( chest, 0, a, 0, 8, "water" ) == TransferResult.Changed && Count( a ) == 8 );
Check( "division", TransferService.Move( a, 0, a, 1, 3, "water" ) == TransferResult.Ok && a.Slots[0].Quantity == 5 );
Check( "fusion", TransferService.Move( a, 1, a, 0, 3, "water" ) == TransferResult.Ok && a.Slots[1] == null );
Check( "quantité négative", TransferService.Move( a, 0, b, 0, -1, "water" ) == TransferResult.InvalidQuantity );
Check( "case invalide", TransferService.Move( a, 0, b, 99, 1, "water" ) == TransferResult.InvalidSlot );

var hands = new Container( 9, 50000 );
var pockets = new Container( 6, 50000 );
var backpack = new Container( 6, 50000 );
Check( "15 places de base et 6 places de sac", hands.Slots.Length + pockets.Slots.Length == 15 && backpack.Slots.Length == 6 );
hands.Add( water, 7 );
Check( "mains vers stockage", TransferService.Move( hands, 0, pockets, 5, 7, "water" ) == TransferResult.Ok && hands.Slots[0] == null );
Check( "stockage vers sac", TransferService.Move( pockets, 5, backpack, 5, 3, "water" ) == TransferResult.Ok && backpack.Slots[5].Quantity == 3 );
Check( "sac vers mains", TransferService.Move( backpack, 5, hands, 8, 3, "water" ) == TransferResult.Ok && hands.Slots[8].Quantity == 3 );
var indivisible = new ItemType( "single", "Objet", 5, 1, CanSplit: false );
var fixedStacks = new Container( 3, 100 );
fixedStacks.Add( indivisible, 9 );
Check( "objet indivisible", TransferService.Move( fixedStacks, 0, fixedStacks, 2, 1, "single" ) == TransferResult.InvalidQuantity );
Check( "fusion partielle interdite", TransferService.Move( fixedStacks, 0, fixedStacks, 1, 5, "single" ) == TransferResult.InvalidQuantity );

var small = new Container( 1, 500 );
Check( "trop lourd", !small.Add( brick, 1 ) );
small.Add( water, 5 );
Check( "inventaire plein", TransferService.Move( a, 0, small, 0, 8, "water" ) == TransferResult.TooHeavy && Count( a ) == 8 && Count( small ) == 5 );

chest.IsClosed = true;
Check( "coffre détruit", TransferService.Move( a, 0, chest, 0, 1, "water" ) == TransferResult.Closed && Count( a ) == 8 );

var random = new Random( 42 );
var boxes = new[] { a, b, new Container( 4, 3000 ) };
b.Add( brick, 7 );
int total = boxes.Sum( Count );
bool valid = true;
for ( int i = 0; i < 20000; i++ )
{
	var from = boxes[random.Next( 3 )];
	int slot = random.Next( 4 );
	TransferService.Move( from, slot, boxes[random.Next( 3 )], random.Next( 4 ), random.Next( 1, 11 ), from.Slots[slot]?.Type.Id );
	valid &= boxes.Sum( Count ) == total && boxes.All( c => c.Weight <= c.MaxWeight && c.Slots.All( s => s == null || (s.Quantity > 0 && s.Quantity <= s.Type.MaxStack) ) );
}
Check( "20000 transferts sans perte ni duplication", valid );

var limiter = new RateLimiter();
Check( "anti-spam", Enumerable.Range( 0, 100 ).Count( _ => limiter.TryTake( 100 ) ) == 10 );

return failed + PlayerInventoryTests.Run() + InventoryServerTests.Run() + BridgeTests.Run() + WeightTests.Run();
