using System;
using System.Collections.Generic;
using System.Linq;
using Dxura.RP.Game;
using Dxura.RP.Shared;
using Sandbox;

namespace UnionInventory;

/// <summary>
/// Objets du mode de jeu DXRP. Équipements : ranger retire l'arme de DXRP, l'utiliser la lui rend,
/// elle n'existe jamais des deux côtés. Entités (nourriture...) : objet neuf, qui apparaît à l'utilisation.
/// </summary>
public sealed class DxrpItemProvider : IInventoryItemProvider, IInventoryItemBehavior, IItemDiagnostics
{
	readonly List<IncompatibleItem> _incompatible = new();
	public string ProviderId => DxrpMapping.ProviderId;
	public IEnumerable<IncompatibleItem> Incompatible => _incompatible;

	// Une entité peut être une imprimante ou un laboratoire : chacune doit être activée par son propre poids.
	public bool AcceptsDefaultWeight( string localId ) => !localId.StartsWith( DxrpMapping.EntityPrefix );
	public string Warning( string localId ) => localId.StartsWith( DxrpMapping.EntityPrefix )
		? "entité : apparaît neuve à l'utilisation ; une entité déjà posée ne se ramasse pas" : null;

	public IEnumerable<ItemType> GetItems( Action<string> report )
	{
		_incompatible.Clear();
		var items = new List<ItemType>();
		// Vide tant que la configuration du mode de jeu n'est pas arrivée du portail.
		var mode = Config.Current?.GameMode;
		if ( mode == null ) return items;

		foreach ( var dto in mode.Equipments )
		{
			var content = dto.Content();
			var reason = dto.GameModeAddonContentId == Constants.HandsEquipmentId ? "mains nues : pas un objet"
				: content == null || content.AddonContentId == Guid.Empty ? "contenu d'addon introuvable"
				: string.IsNullOrWhiteSpace( dto.PrefabPath() ) ? "aucun prefab"
				: null;
			if ( reason != null )
			{
				_incompatible.Add( new( $"{DxrpMapping.EquipmentPrefix}{dto.Id:N}", dto.DisplayName(), reason ) );
				continue;
			}
			// Un lot (Quantity > 1) n'a pas de prix unitaire : il n'est pas calculé.
			var price = mode.MarketItems
				.Where( m => m.Type == GameModeMarketItemType.Equipment && m.ReferenceId == dto.Id && m.Quantity == 1 )
				.OrderBy( m => m.SortOrder ).Select( m => (int?)m.Cost ).FirstOrDefault();
			items.Add( DxrpMapping.ToType( new( content.AddonContentId, dto.DisplayName(), dto.DisplayDescription(),
				dto.DisplayIcon(), content.Grouping, price ) ) );
		}

		// Des variantes (imprimantes bronze, argent...) partagent un même contenu d'addon : son id ne suffit plus.
		var shared = mode.Entities.Select( x => x.Content() ).Where( x => x != null )
			.GroupBy( x => x.AddonContentId ).Where( x => x.Count() > 1 ).Select( x => x.Key ).ToHashSet();

		foreach ( var dto in mode.Entities )
		{
			var content = dto.Content();
			var reason = content == null || content.AddonContentId == Guid.Empty ? "contenu d'addon introuvable"
				: string.IsNullOrWhiteSpace( dto.PrefabPath() ) ? "aucun prefab"
				: null;
			if ( reason != null )
			{
				// Préfixe distinct : ces lignes ne sont pas des entités activables par un poids.
				_incompatible.Add( new( $"invalide/{dto.Id:N}", dto.DisplayName(), reason ) );
				continue;
			}
			var price = mode.MarketItems
				.Where( m => m.Type == GameModeMarketItemType.Entity && m.ReferenceId == dto.Id && m.Quantity == 1 )
				.OrderBy( m => m.SortOrder ).Select( m => (int?)m.Cost ).FirstOrDefault();
			items.Add( DxrpMapping.ToEntityType( new( shared.Contains( content.AddonContentId ) ? content.Id : content.AddonContentId, dto.DisplayName(), dto.DisplayDescription(),
				content.IconPath, content.Grouping, price ) ) );
		}
		return items;
	}

	static GameModeEquipmentDto Resolve( string itemId ) =>
		DxrpMapping.TryParse( itemId, out var id ) && GameModeAddonContents.FindByAddonContentId( id ) is { } content
			? GameModeEquipments.FindById( content.Id )
			: null;

	internal static GameModeEntityDto ResolveEntity( string itemId ) =>
		DxrpMapping.TryParseEntity( itemId, out var id )
			&& (GameModeAddonContents.FindByAddonContentId( id ) ?? GameModeAddonContents.FindById( id )) is { } content
			? GameModeEntities.FindById( content.Id )
			: null;

	/// <summary>Mort, emprisonné ou étourdi au taser (prélude à l'arrestation).</summary>
	internal static bool IsDisabled( Player player ) =>
		player.IsDead || player.Restricted || player.HasStatus( Constants.StunStatus );

	internal static bool CanAct( Player player ) => player.IsValid() && !IsDisabled( player ) && !player.IsEmoting;

	// CanDrop faux : équipement de métier, rendu à chaque réapparition. Le ranger le dupliquerait.
	internal static bool IsStorable( Player player, Equipment equipment ) =>
		equipment.IsValid() && equipment.Enabled && equipment.CanDrop && player.Equipment.Contains( equipment )
		&& equipment.EquipmentId != Constants.HandsEquipmentId;

	internal static string HeldLabel( InventoryComponent inventory )
	{
		var player = inventory.GetComponent<Player>();
		if ( !CanAct( player ) ) return null;
		var equipment = player.CurrentEquipment;
		return IsStorable( player, equipment ) ? equipment.Resource?.DisplayName() : null;
	}

	public bool CanUse( InventoryComponent inventory, ItemStack item )
	{
		var player = inventory.GetComponent<Player>();
		if ( DxrpMapping.TryParseEntity( item.Type.Id, out _ ) ) return CanSpawn( player, ResolveEntity( item.Type.Id ) );
		var resource = Resolve( item.Type.Id );
		// Déjà en main : GiveHost rechargerait l'arme au lieu de rendre celle-ci.
		return CanAct( player ) && resource != null && !player.HasEquipment( resource )
			&& player.CanTake( resource ) == Player.PickupResult.Pickup
			&& GameObject.GetPrefab( resource.PrefabPath() ).IsValid();
	}

	public bool Use( InventoryComponent inventory, ItemStack item )
	{
		var player = inventory.GetComponent<Player>();
		if ( DxrpMapping.TryParseEntity( item.Type.Id, out _ ) ) return Spawn( player, ResolveEntity( item.Type.Id ) );
		var resource = Resolve( item.Type.Id );
		Equipment equipment;
		try { equipment = player.GiveHost( resource, true, true ); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Don d'équipement en erreur : {e.Message}" );
			// Si l'arme est déjà là, rendre aussi l'objet la dupliquerait.
			return player.HasEquipment( resource );
		}
		if ( !equipment.IsValid() ) return false;
		// L'arme est donnée : une erreur ci-dessous ne doit plus rendre l'objet, sinon il serait dupliqué.
		try { Restore( equipment, item.Data ); }
		catch ( Exception e ) { Log.Error( $"[inventory] État de l'arme non restauré : {e.Message}" ); }
		return true;
	}

	// Mêmes contrôles que la commande DXRP /useitem.
	static bool CanSpawn( Player player, GameModeEntityDto dto ) =>
		CanAct( player ) && dto != null
		&& (dto.Limit <= 0 || GameModeMarketItems.GetOwnedEntityCount( player, dto.GameModeAddonContentId ) < dto.Limit)
		&& GameObject.GetPrefab( dto.PrefabPath() ).IsValid();

	static bool Spawn( Player player, GameModeEntityDto dto )
	{
		GameObject spawned = null;
		try
		{
			spawned = dto.CloneHost( GameUtils.GetSpawnPosition( player.AimRay ), Rotation.Identity );
			if ( !spawned.IsValid() ) return false;
			if ( spawned.GetComponent<BaseEntity>() is { } entity ) entity.Owner = player.SteamId;
			spawned.NetworkSpawn( player.Connection );
			return true;
		}
		catch ( Exception e )
		{
			if ( spawned.IsValid() ) spawned.Destroy();
			Log.Error( $"[inventory] Apparition de l'entité impossible : {e.Message}" );
			return false;
		}
	}

	public Model WorldModel( string itemId ) => Resolve( itemId )?.GetWorldModel();

	internal static AmmoComponent AmmoOf( Equipment equipment ) =>
		equipment.Components.Get<AmmoComponent>( FindMode.EverythingInSelfAndDescendants );

	internal static string Capture( Equipment equipment )
	{
		var ammo = AmmoOf( equipment );
		return Json.Serialize( new DxrpEquipmentState
		{
			Ammo = ammo.IsValid() ? ammo.Ammo : null,
			ReserveAmmo = ammo.IsValid() ? ammo.ReserveAmmo : null,
			MarketItemId = equipment.MarketItemId,
			SkinId = equipment.SkinForced ? Guid.Empty : equipment.SkinId
		} );
	}

	static void Restore( Equipment equipment, string data )
	{
		if ( string.IsNullOrEmpty( data ) ) return; // Objet donné neuf.
		var state = Json.Deserialize<DxrpEquipmentState>( data );
		equipment.MarketItemId = state.MarketItemId;
		if ( state.SkinId != Guid.Empty )
		{
			equipment.SkinId = state.SkinId;
			equipment.SkinCarried = true;
		}
		var ammo = AmmoOf( equipment );
		if ( ammo.IsValid() && state.Ammo is { } loaded && state.ReserveAmmo is { } reserve )
			ammo.UpdateAmmoValues( Math.Clamp( loaded, 0, ammo.MaxAmmo ), Math.Clamp( reserve, 0, ammo.MaxReserveAmmo ) );
	}
}

public sealed partial class InventoryComponent
{
	/// <summary>Hôte : range l'équipement DXRP tenu en main.</summary>
	public TransferResult StoreHeldEquipment()
	{
		if ( !Networking.IsHost || !IsReady ) return TransferResult.Unavailable;
		var player = GetComponent<Player>();
		if ( !DxrpItemProvider.CanAct( player ) ) return TransferResult.Unavailable;
		var equipment = player.CurrentEquipment;
		if ( !DxrpItemProvider.IsStorable( player, equipment ) ) return TransferResult.Unavailable;
		return StoreEquipment( player, equipment, -1 );
	}

	TransferResult StoreEquipment( Player player, Equipment equipment, int preferredHand )
	{
		// Une arme rangée à la ceinture peut être désactivée : le retrait se vérifie alors dans la liste.
		bool wasEnabled = equipment.Enabled;
		var content = equipment.Resource?.Content();
		if ( content == null ) return TransferResult.Unavailable;

		// Les munitions sont sauvegardées. Tout autre état (jerrican...) serait perdu : il doit être neuf.
		var prefab = GameObject.GetPrefab( equipment.Resource.PrefabPath() );
		if ( !prefab.IsValid() || equipment.Components.GetAll<IDroppedWeaponState>( FindMode.EverythingInSelfAndDescendants )
			.Any( state => state is not AmmoComponent && !state.IsAsGoodAsNew( prefab ) ) )
			return TransferResult.Unavailable;

		return Deposit( DxrpMapping.ItemId( content.AddonContentId ), DxrpItemProvider.Capture( equipment ), () =>
		{
			try { player.RemoveEquipment( equipment ); }
			catch ( Exception e )
			{
				// Arme toujours là : annuler le rangement. Déjà détruite : le garder, sinon elle serait perdue.
				if ( equipment.IsValid() && (wasEnabled ? equipment.Enabled : player.Equipment.Contains( equipment )) ) throw;
				Log.Warning( $"[inventory] Retrait DXRP signalé en erreur après coup : {e.Message}" );
			}
		}, preferredHand );
	}

	Equipment _drawn;

	[Rpc.Host]
	public void RequestEquipHand( int index )
	{
		if ( Allowed() ) ApplyEquipHand( index );
	}

	/// <summary>
	/// Hôte : la touche d'une case sort son arme ; la même touche la range. L'arme est soit dans
	/// l'inventaire, soit dans DXRP, jamais des deux côtés.
	/// </summary>
	internal void ApplyEquipHand( int index )
	{
		if ( index < 0 || index >= HandCount || !IsReady || Blocked ) return;
		var player = GetComponent<Player>();
		if ( !DxrpItemProvider.CanAct( player ) ) return;

		bool isOut = DrawnHand >= 0 && _drawn.IsValid() && player.Equipment.Contains( _drawn );
		if ( !isOut ) DrawnHand = -1;
		else
		{
			bool onlyHolster = index == DrawnHand && Hands.Slots[index] == null;
			// Sortie mais plus en main (la roue d'outils a pris les mains) : la touche la reprend.
			if ( onlyHolster && player.CurrentEquipment != _drawn )
			{
				player.Switch( _drawn );
				return;
			}
			// L'arme sortie est rangée d'abord ; en cas d'échec rien d'autre ne change.
			var stored = _drawn.CanDrop ? StoreEquipment( player, _drawn, DrawnHand ) : TransferResult.Unavailable;
			if ( stored != TransferResult.Ok )
			{
				player.Error( stored == TransferResult.TooHeavy ? "Poids maximal atteint."
					: stored == TransferResult.StackFull ? "Inventaire plein." : "Impossible de ranger l'arme sortie." );
				return;
			}
			DrawnHand = -1;
			_drawn = null;
			if ( onlyHolster ) return;
		}

		var stack = Hands.Slots[index];
		if ( stack == null || !DxrpMapping.TryParse( stack.Type.Id, out var contentId )
			|| GameModeAddonContents.FindByAddonContentId( contentId ) is not { } content
			|| GameModeEquipments.FindById( content.Id ) is not { } resource ) return;
		if ( player.HasEquipment( resource ) )
		{
			player.Error( "Tu as déjà cette arme sur toi." );
			return;
		}
		// Même chemin que « Utiliser » : contrôles, retrait sauvegardé, puis don par DXRP.
		ApplyUse( index, stack.Type.Id, InventoryArea.Hands, 0, Hands.Revision( index ) );
		_drawn = player.Equipment.FirstOrDefault( x => x.EquipmentId == resource.GameModeAddonContentId );
		if ( _drawn.IsValid() ) DrawnHand = index;
		else player.Error( "Impossible de sortir cette arme." );
	}

	[Rpc.Host]
	public void RequestStoreEquipment()
	{
		if ( Allowed() ) ApplyStoreEquipment();
	}

	internal void ApplyStoreEquipment()
	{
		// Lu avant le rangement : sans poids, l'équipement n'est pas au catalogue.
		var content = GetComponent<Player>()?.CurrentEquipment?.Resource?.Content();
		bool unknown = content != null && UnionItems.Find( DxrpMapping.ItemId( content.AddonContentId ) ) == null;
		var result = StoreHeldEquipment();
		var player = GetComponent<Player>();
		if ( !player.IsValid() ) return;
		if ( result == TransferResult.Ok ) player.Success( "Équipement rangé dans l'inventaire." );
		else player.Error( result == TransferResult.TooHeavy ? "Poids maximal atteint."
			: result == TransferResult.StackFull ? "Inventaire plein." : unknown ? "Poids non configuré pour cet équipement." : "Impossible de ranger cet équipement." );
	}
}

public static class DxrpItemCommands
{
	/// <summary>Range l'équipement tenu en main. Peut être liée à une touche : bind k union_store.</summary>
	[ConCmd( "union_store" )]
	public static void Store()
	{
		var inventory = Sandbox.Game.ActiveScene?.GetAllComponents<InventoryComponent>().FirstOrDefault( x => !x.IsProxy );
		if ( inventory != null ) Request( inventory );
	}

	internal static void EquipHand( InventoryComponent inventory, int index )
	{
		if ( !Networking.IsActive && Networking.IsHost ) inventory.ApplyEquipHand( index );
		else inventory.RequestEquipHand( index );
	}

	internal static void Request( InventoryComponent inventory )
	{
		if ( !Networking.IsActive && Networking.IsHost ) inventory.ApplyStoreEquipment();
		else inventory.RequestStoreEquipment();
	}
}

/// <summary>
/// Règles DXRP appliquées aux objets DXRP rangés. Les objets Union et natifs ne sont pas concernés.
/// Mort et changement de métier suivent les réglages de la poche DXRP ; l'arrestation retire les armes,
/// comme DXRP le fait pour l'équipement porté. Les objets sont posés au sol, jamais détruits.
/// </summary>
public sealed partial class InventoryComponent : IGameEvents
{
	bool? _wasPrisoner;
	Vector3 _lastFreePosition;

	static bool IsDxrp( ItemStack stack ) => stack.Type.Id.StartsWith( DxrpMapping.ProviderId + ":", StringComparison.Ordinal );
	bool IsOf( Player player ) => Networking.IsHost && player.IsValid() && player == GetComponent<Player>();

	void IGameEvents.OnPlayerKillHost( Player player )
	{
		if ( IsOf( player ) && Config.Current.Game.DropPocketsOnDeath && !player.Restricted )
			ForceDrop( IsDxrp, player.DeathExitPositionHost ?? WorldPosition );
	}

	void IGameEvents.OnPlayerJobChangedHost( Player player, GameModeJobDto before, GameModeJobDto after )
	{
		if ( IsOf( player ) && Config.Current.Game.DropPocketsOnJobChange && !player.Restricted )
			ForceDrop( IsDxrp, WorldPosition );
	}

	// DXRP n'émet pas d'événement d'arrestation avant la téléportation : la liste des prisonniers est suivie.
	// Restricted seul ne suffit pas, les mini-jeux l'utilisent aussi.
	internal void WatchArrest()
	{
		var player = GetComponent<Player>();
		if ( !player.IsValid() ) return;
		var jail = Governance.Current;
		if ( !jail.IsValid() || !jail.Prisoners.ContainsKey( player.SteamId ) )
		{
			_wasPrisoner = false;
			_lastFreePosition = WorldPosition;
			return;
		}
		bool arrested = _wasPrisoner == false;
		if ( arrested && !IsReady ) return;
		_wasPrisoner = true;
		// Déjà prisonnier à la première observation (reconnexion) : rien à retirer une seconde fois.
		if ( !arrested || UnionItems.ReadOverrides( message => Log.Warning( $"[inventory] {message}" ) )?.KeepEquipmentOnArrest == true )
			return;
		ForceDrop( stack => DxrpMapping.TryParse( stack.Type.Id, out _ ), _lastFreePosition );
	}
}

/// <summary>Enregistre la source DXRP, suit le mode de jeu et applique ses règles.</summary>
public sealed class DxrpItemBridge : GameObjectSystem<DxrpItemBridge>
{
	GameModeDto _seen;

	public DxrpItemBridge( Scene scene ) : base( scene )
	{
		UnionItems.Register( new DxrpItemProvider() );
		InventoryComponent.InteractionBlocked = inventory =>
			inventory.GetComponent<Player>() is { } player && player.IsValid() && DxrpItemProvider.IsDisabled( player );
		InventoryComponent.HeldEquipmentLabel = DxrpItemProvider.HeldLabel;
		InventoryComponent.StoreHeldRequest = DxrpItemCommands.Request;
		Listen( Stage.StartFixedUpdate, 0, Watch, "UnionDxrpItems" );
		InventoryComponent.SharedDigitKeys = false;
		InventoryComponent.EquipHandRequest = DxrpItemCommands.EquipHand;
		InventoryComponent.KeysReserved = KeysReserved;
		InventoryComponent.RankPermission = ( inventory, permission ) =>
			inventory.GetComponent<Player>() is { } player && player.IsValid() && RankSystem.HasPermission( player.SteamId, permission );
		// Avant les OnUpdate : DXRP lit ses touches d'équipement dans celui du joueur.
		Listen( Stage.StartUpdate, 0, ReserveKeys, "UnionDxrpKeys" );
	}

	void ReserveKeys()
	{
		if ( !InventoryComponent.SharedDigitKeys || InventoryComponent.TextInputFocused
			|| Input.Keyboard.Down( InventoryComponent.GameKeyModifier ) ) return;
		// Tant que la barre n'est pas reçue, DXRP garde ses touches.
		var inventory = Scene.GetAllComponents<InventoryComponent>().FirstOrDefault( x => !x.IsProxy && x.View?.Hands != null );
		if ( inventory == null ) return;
		// Équipement verrouillé par DXRP : il ne changera pas d'arme, et ses tables de jeu lisent ces touches.
		if ( KeysReserved( inventory ) ) return;
		// Les cases vides sont aussi retirées : la barre Union est la seule à changer de case sans Alt.
		for ( int i = 1; i <= InventoryComponent.HandCount; i++ ) Input.Clear( $"Slot{i}" );
		Input.Clear( "SlotPrev" );
		Input.Clear( "SlotNext" );
	}

	static bool KeysReserved( InventoryComponent inventory ) =>
		inventory.GetComponent<Player>() is { } player && player.IsValid() && (player.CantSwitch || player.IsSeatHandsOnly);

	void Watch()
	{
		var mode = Config.Current?.GameMode;
		if ( !ReferenceEquals( mode, _seen ) )
		{
			_seen = mode;
			InventoryComponent.ReloadCatalog( Scene );
			if ( Networking.IsHost && mode != null ) ItemAdmin.TryScan();
		}
		// Sans équipement DXRP (scène de démonstration), la barre garde ses touches habituelles.
		InventoryComponent.SharedDigitKeys = mode?.Equipments.Count > 0;
		if ( !Networking.IsHost || mode == null ) return;
		foreach ( var inventory in Scene.GetAllComponents<InventoryComponent>().ToList() )
			inventory.WatchArrest();
	}
}
