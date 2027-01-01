// Substituts des types DXRP utilisés : signatures relevées dans le code de dxura.rp, comportement simplifié.
using Sandbox;

namespace Sandbox
{
	public enum Stage { StartFixedUpdate, StartUpdate }
	public class GameObjectSystem<T>
	{
		public Scene Scene { get; }
		public GameObjectSystem( Scene scene ) => Scene = scene;
		public Dictionary<Stage, Action> Listeners = new();
		public void Tick() => Listeners[Stage.StartFixedUpdate]();
		public void Keys() => Listeners[Stage.StartUpdate]();
		protected void Listen( Stage stage, int order, Action action, string name ) => Listeners[stage] = action;
	}
}

namespace Dxura.RP.Shared
{
	public enum Permission { CommandGiveEquipment }
	public enum GameModeMarketItemType { Entity, Equipment }
	public class GameModeAddonContentDto
	{
		public Guid Id { get; init; }
		public Guid AddonContentId { get; init; }
		public string Grouping { get; init; }
		public string IconPath { get; init; }
		public string Name { get; init; }
		public string PrimaryReference { get; init; }
	}
	public class GameModeEquipmentDto { public Guid Id { get; init; } public Guid GameModeAddonContentId { get; init; } }
	public class GameModeEntityDto { public Guid Id { get; init; } public Guid GameModeAddonContentId { get; init; } public string Label { get; init; } public int Limit { get; init; } }
	public class GameModeJobDto { }
	public class GameModeMarketItemDto
	{
		public GameModeMarketItemType Type { get; init; }
		public Guid? ReferenceId { get; init; }
		public int SortOrder { get; init; }
		public int Cost { get; init; }
		public int Quantity { get; init; } = 1;
	}
	public class GameModeDto
	{
		public List<GameModeAddonContentDto> Contents { get; } = new();
		public List<GameModeEquipmentDto> Equipments { get; } = new();
		public List<GameModeEntityDto> Entities { get; } = new();
		public List<GameModeMarketItemDto> MarketItems { get; } = new();
	}
}

namespace Dxura.RP.Game
{
	using Dxura.RP.Shared;

	public class GameConfig
	{
		public bool DropPocketsOnDeath { get; set; } = true;
		public bool DropPocketsOnJobChange { get; set; } = true;
	}
	public class Config
	{
		public GameConfig Game { get; } = new();
		public static Config Current { get; } = new();
		public GameModeDto GameMode { get; set; } = new();
	}
	public static class Constants { public const string StunStatus = "stun"; public static readonly Guid HandsEquipmentId = new( "2e3ff5a0-f2a2-4036-9542-41b1f56d0b13" ); }
	public static class GameModeAddonContents
	{
		public static GameModeAddonContentDto FindById( Guid? id ) => Config.Current.GameMode.Contents.FirstOrDefault( x => x.Id == id );
		public static GameModeAddonContentDto FindByAddonContentId( Guid? id ) => Config.Current.GameMode.Contents.FirstOrDefault( x => x.AddonContentId == id );
	}
	public static class GameModeEquipments
	{
		public static GameModeEquipmentDto FindById( Guid? contentId ) => Config.Current.GameMode.Equipments.FirstOrDefault( x => x.GameModeAddonContentId == contentId );
	}
	public static class GameModeExtensions
	{
		public static GameModeAddonContentDto Content( this GameModeEquipmentDto d ) => d == null ? null : GameModeAddonContents.FindById( d.GameModeAddonContentId );
		public static string PrefabPath( this GameModeEquipmentDto d ) => d.Content()?.PrimaryReference ?? "";
		public static string DisplayName( this GameModeEquipmentDto d ) => d.Content()?.Name ?? "";
		public static string DisplayDescription( this GameModeEquipmentDto d ) => "";
		public static string DisplayIcon( this GameModeEquipmentDto d ) => d.Content()?.IconPath ?? "";
		public static Model GetWorldModel( this GameModeEquipmentDto d ) => new();
		public static string DisplayName( this GameModeEntityDto d ) => d.Label;
	}
	public static class PlayerExtensions
	{
		public static string Last;
		public static void Success( this Player player, string message ) => Last = message;
		public static void Error( this Player player, string message ) => Last = message;
	}
	public interface IGameEvents
	{
		void OnPlayerKillHost( Player player ) { }
		void OnPlayerJobChangedHost( Player player, GameModeJobDto before, GameModeJobDto after ) { }
	}
	public class Governance : Component
	{
		public static Governance Current { get; set; }
		public Dictionary<long, float> Prisoners { get; } = new();
	}
	public class BaseEntity : Component { public long Owner { get; set; } }
	public static class GameUtils { public static List<Player> Players = new(); public static Vector3 GetSpawnPosition( Ray ray ) => new( 30, 0, 0 ); }
	public static class GameModeEntities
	{
		public static GameModeEntityDto FindById( Guid? contentId ) => Config.Current.GameMode.Entities.FirstOrDefault( x => x.GameModeAddonContentId == contentId );
	}
	public static class GameModeMarketItems
	{
		public static int GetOwnedEntityCount( Player player, Guid? contentId ) => Entities.Spawned.Count( x => x.GameObject.Spawned && x.GetComponent<BaseEntity>().Owner == player.SteamId );
	}
	/// <summary>Entités apparues pendant le test.</summary>
	public static class Entities
	{
		public static List<BaseEntity> Spawned = new();
		public static bool FailSpawn;
		public static GameModeAddonContentDto Content( this GameModeEntityDto d ) => d == null ? null : GameModeAddonContents.FindById( d.GameModeAddonContentId );
		public static string PrefabPath( this GameModeEntityDto d ) => d.Content()?.PrimaryReference ?? "";
		public static string DisplayDescription( this GameModeEntityDto d ) => "";
		public static GameObject CloneHost( this GameModeEntityDto d, Vector3 position, Rotation rotation )
		{
			var go = new GameObject { WorldPosition = position, FailSpawn = () => FailSpawn };
			Spawned.Add( go.Add( new BaseEntity() ) );
			return go;
		}
	}
	public interface IDroppedWeaponState { bool IsAsGoodAsNew( GameObject prefab ); }
	public class AmmoComponent : Component, IDroppedWeaponState
	{
		public int Ammo { get; set; } = 30;
		public int MaxAmmo { get; set; } = 30;
		public int ReserveAmmo { get; set; } = 90;
		public int MaxReserveAmmo { get; set; } = 90;
		public void UpdateAmmoValues( int ammo, int reserve ) => (Ammo, ReserveAmmo) = (ammo, reserve);
		public bool IsAsGoodAsNew( GameObject prefab ) => false;
	}
	public class FuelState : Component, IDroppedWeaponState { public bool Fresh = true; public bool IsAsGoodAsNew( GameObject prefab ) => Fresh; }
	public class Equipment : Component
	{
		public Guid EquipmentId { get; set; }
		public Guid MarketItemId { get; set; }
		public Guid SkinId { get; set; }
		public bool SkinCarried { get; set; }
		public bool SkinForced { get; set; }
		public bool CanDrop { get; set; }
		public bool Enabled { get; set; } = true;
		public GameModeEquipmentDto Resource => GameModeEquipments.FindById( EquipmentId );
	}
	public class Player : Component
	{
		public enum PickupResult { None, Pickup, Refill }
		public bool IsDead { get; set; }
		public HashSet<string> Statuses { get; } = new();
		public bool HasStatus( string status ) => Statuses.Contains( status );
		public bool Restricted { get; set; }
		public bool IsEmoting { get; set; }
		/// <summary>Panne simulée de GiveHost.</summary>
		public bool RefuseGive { get; set; }
		public bool ThrowOnRemove { get; set; }
		/// <summary>Erreur levée alors que DXRP a déjà agi.</summary>
		public bool ThrowAfterRemove { get; set; }
		public bool ThrowAfterGive { get; set; }
		public long SteamId { get; set; } = 7;
		public string DisplayName { get; set; } = "Admin";
		public string SteamName { get; set; } = "admin";
		public Connection Connection => Network.Owner;
		public Ray AimRay => default;
		public Vector3? DeathExitPositionHost { get; set; }
		public List<Equipment> Equipment { get; } = new();
		public Equipment CurrentEquipment { get; set; }
		public bool CantSwitch { get; set; }
		public bool IsSeatHandsOnly { get; set; }
		public void Switch( Equipment e ) { if ( !CantSwitch && Equipment.Contains( e ) ) CurrentEquipment = e; }
		public bool HasEquipment( GameModeEquipmentDto r ) => Equipment.Any( x => x.EquipmentId == r.GameModeAddonContentId );
		public PickupResult CanTake( GameModeEquipmentDto r ) => HasEquipment( r ) ? PickupResult.Refill : PickupResult.Pickup;
		public Equipment GiveHost( GameModeEquipmentDto r, bool makeActive = true, bool canDrop = true )
		{
			if ( RefuseGive ) return null;
			var go = new GameObject();
			var e = go.Add( new Equipment { EquipmentId = r.GameModeAddonContentId, CanDrop = canDrop } );
			go.Add( new AmmoComponent() );
			Equipment.Add( e );
			if ( makeActive ) CurrentEquipment = e;
			if ( ThrowAfterGive ) throw new InvalidOperationException( "panne" );
			return e;
		}
		public void RemoveEquipment( Equipment e )
		{
			if ( ThrowOnRemove ) throw new InvalidOperationException( "panne" );
			Equipment.Remove( e );
			e.Enabled = false;
			e.GameObject.Destroy();
			if ( CurrentEquipment == e ) CurrentEquipment = null;
			if ( ThrowAfterRemove ) throw new InvalidOperationException( "panne" );
		}
	}
}

namespace Dxura.RP.Game
{
	using Dxura.RP.Shared;
	public class CommandForm { public CommandForm( string syntax ) { } }
	public interface ICommand
	{
		string Command { get; }
		string Help { get; }
		CommandForm[] Usage => null;
		Permission[] RequiredPermissions => null;
		bool ExecuteHost( Player caller, string[] args, string raw );
	}
	public static class RankSystem
	{
		public static HashSet<long> Admins = new();
		public static bool Targetable = true;
		public static bool HasPermission( long steamId, Permission permission ) => Admins.Contains( steamId );
		public static HashSet<(long, string)> Grants = new();
		public static bool HasPermission( long steamId, string permission ) => Grants.Contains( (steamId, permission) );
		public static bool CanTarget( long caller, long target ) => Targetable;
	}
	public static class Chat { public static string Last; }
	public static class ChatExtensions
	{
		public static void ChatError( this Player player, string message ) => Chat.Last = message;
		public static void ChatSuccess( this Player player, string message ) => Chat.Last = message;
		public static void ChatInfo( this Player player, string message ) { }
	}
}
