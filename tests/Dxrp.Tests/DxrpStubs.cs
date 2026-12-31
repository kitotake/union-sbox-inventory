// Substituts minimaux de DXRP : signatures utilisées par le service, pas le comportement réel.
namespace Dxura.RP.Game
{
	public sealed class Player : Sandbox.Component { public long SteamId; }
	public interface IGameEvents
	{
		void OnPlayerSpawnedHost( Player player ) { }
		void OnPlayerDisconnectHost( long steamId ) { }
	}
}
namespace Dxura.RP.Game.Addons
{
	public sealed class AddonServiceAttribute : Attribute { }
}
