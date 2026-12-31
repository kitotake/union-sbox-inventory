using Dxura.RP.Game;
using Sandbox;
using UnionInventory;

int failed = 0;
void Check( string name, bool ok ) { Console.WriteLine( $"{(ok ? "OK  " : "KO  ")} {name}" ); if ( !ok ) failed++; }

IGameEvents events = new UnionInventoryService();
Player Spawn( long steamId )
{
	var player = new GameObject().Add( new Player { SteamId = steamId } );
	events.OnPlayerSpawnedHost( player );
	return player;
}
InventoryComponent Of( Player player ) => player.Components.Get<InventoryComponent>();

var id = Guid.NewGuid();
var first = Spawn( 1 );
Check( "liaison du personnage", UnionInventoryService.BindCharacter( first, id ) );
var second = Spawn( 1 );
Check( "réapparition : personnage transféré", Of( second ).PersistentCharacterId == id && Of( first ).PersistentCharacterId == Guid.Empty );
Check( "réapparition : nouvelle liaison acceptée", UnionInventoryService.BindCharacter( second, id ) );

FileSystem.Data.FailWrite = _ => true;
var third = Spawn( 1 );
Check( "réapparition, disque en panne : ancien personnage conservé", Of( second ).PersistentCharacterId == id && Of( third ).PersistentCharacterId == Guid.Empty );
FileSystem.Data.FailWrite = _ => false;
Check( "après réparation : liaison sur le nouveau joueur", UnionInventoryService.BindCharacter( third, id ) && Of( second ).PersistentCharacterId == Guid.Empty );

Console.WriteLine( $"{failed} échec(s)" );
return failed;
