using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Sandbox;

namespace UnionInventory;

/// <summary>Adaptateur des objets natifs de s&amp;box : prefabs portant un BaseInventoryItem.</summary>
public sealed class SandboxItemProvider : IInventoryItemProvider, IItemDiagnostics
{
	readonly List<IncompatibleItem> _incompatible = new();
	public IEnumerable<IncompatibleItem> Incompatible => _incompatible;
	public string Warning( string localId ) => "poids non fourni par s&box : valeur par défaut à confirmer ; rangeable, non équipable";

	public const string Id = "sbox";
	public const int MaxDataLength = 32768;

	/// <summary>L'inventaire natif n'a pas de poids : valeur appliquée en grammes.</summary>
	public static int DefaultWeight { get; set; } = 1000;

	public string ProviderId => Id;

	public static string ItemId( string prefabPath ) => $"{Id}:{prefabPath.ToLowerInvariant()}";

	public IEnumerable<ItemType> GetItems( Action<string> report )
	{
		_incompatible.Clear();
		foreach ( var file in ResourceLibrary.GetAll<PrefabFile>() )
		{
			var item = GameObject.GetPrefab( file.ResourcePath )?.GetComponent<BaseInventoryItem>( true );
			if ( item == null ) continue;
			if ( item is BaseAmmoPickup )
			{
				report( $"Munitions natives non prises en charge : {file.ResourcePath}." );
				_incompatible.Add( new( file.ResourcePath.ToLowerInvariant(), item.DisplayName, "munitions natives (BaseAmmoPickup) non prises en charge" ) );
				continue;
			}
			yield return new ItemType( file.ResourcePath.ToLowerInvariant(), item.DisplayName, 1, DefaultWeight,
				IconPath: item.DisplayIcon?.ResourcePath ?? "", Category: "s&box", CanSplit: false );
		}
	}

	/// <summary>Recrée dans le monde un objet natif à partir de son état sérialisé. Hôte uniquement.</summary>
	public static bool TrySpawn( Scene scene, string data, Vector3 position )
	{
		var spawned = Prepare( scene, data, position );
		if ( spawned == null ) return false;
		try { Activate( spawned ); return true; }
		catch ( Exception e )
		{
			spawned.Destroy();
			Log.Error( $"[inventory] Objet natif non restauré : {e.Message}" );
			return false;
		}
	}

	internal static void Activate( GameObject spawned )
	{
		spawned.Enabled = true;
		if ( Networking.IsActive ) spawned.NetworkSpawn();
	}

	/// <summary>
	/// Recrée l'objet, désactivé et non répliqué. Pour une instance de prefab, l'état est un patch :
	/// Deserialize recharge le prefab d'origine puis applique les modifications.
	/// </summary>
	internal static GameObject Prepare( Scene scene, string data, Vector3 position )
	{
		GameObject spawned = null;
		try
		{
			if ( data == null || data.Length > MaxDataLength || JsonNode.Parse( data ) is not JsonObject json ) return null;
			SceneUtility.MakeIdGuidsUnique( json );
			using ( scene.Push() )
			{
				spawned = new GameObject();
				spawned.Deserialize( json );
				spawned.Enabled = false;
			}
			var item = spawned.GetComponent<BaseInventoryItem>( true );
			if ( !item.IsValid() || !item.CanBeDropped )
			{
				spawned.Destroy();
				return null;
			}
			spawned.WorldPosition = position;
			return spawned;
		}
		catch ( Exception e )
		{
			if ( spawned.IsValid() ) spawned.Destroy();
			Log.Error( $"[inventory] Objet natif non restauré : {e.Message}" );
			return null;
		}
	}
}

/// <summary>
/// À placer sur le joueur, à côté d'InventoryComponent : la touche Utiliser sur un objet natif
/// l'envoie dans l'inventaire Union. Ne pas ajouter d'autre inventaire natif sur ce joueur.
/// </summary>
[Title( "Union - Ramassage des objets natifs" )]
public sealed class UnionNativePickup : BaseInventoryComponent
{
	protected override void OnAwake() => PickupMode = PickupBehaviour.Use;

	public override void PickupWorldItem( BaseInventoryItem item )
	{
		// Côté client, la base transmet la demande à l'hôte, qui revient ici.
		if ( !Networking.IsHost )
		{
			base.PickupWorldItem( item );
			return;
		}
		var union = Components.GetInAncestorsOrSelf<InventoryComponent>();
		if ( union.IsValid() ) union.PickupNative( item, this );
	}

	/// <summary>Validation native complète de s&amp;box (objet libre, OnCanPickup, objet tout juste lâché).</summary>
	internal bool Accepts( BaseInventoryItem item ) => CanPickupWorldItem( item );
}

public sealed partial class InventoryComponent
{
	// Chemin déclenché par un joueur : même limite de fréquence que les autres demandes.
	internal void PickupNative( BaseInventoryItem item, UnionNativePickup bridge )
	{
		if ( _limiter.TryTake( RealTime.Now ) ) TakeNativeItem( item, bridge );
	}

	/// <summary>Hôte uniquement. Range un objet natif posé dans le monde, avec son état.</summary>
	public TransferResult TakeNativeItem( BaseInventoryItem item, BaseInventoryComponent bridge )
	{
		if ( !Networking.IsHost || Blocked || !IsReady || !item.IsValid() || item.GameObject.IsDestroyed || item.Inventory != null || !item.GameObject.Enabled ||
			// Même condition que la restitution : sinon l'objet ne pourrait plus être déposé.
			!item.CanBeDropped ||
			!(bridge is UnionNativePickup union ? union.Accepts( item ) : item.CanPickup( bridge )) ||
			Vector3.DistanceBetween( WorldPosition, item.WorldPosition ) > 180 || !CanSee( item.GameObject ) )
			return TransferResult.Unavailable;
		var source = item.GameObject.IsPrefabInstanceRoot ? item.GameObject.PrefabInstanceSource : null;
		var type = string.IsNullOrEmpty( source ) ? null : UnionItems.Find( SandboxItemProvider.ItemId( source ) );
		if ( type == null )
		{
			Log.Warning( $"[inventory] Objet natif non pris en charge : {item.GameObject.Name} (prefab requis)." );
			return TransferResult.Unavailable;
		}
		var data = item.GameObject.Serialize()?.ToJsonString();
		if ( data == null || data.Length > SandboxItemProvider.MaxDataLength ) return TransferResult.Unavailable;
		var result = TransferService.FindDestination( type, 1, data, out var destination,
			Bag, Pack.Equipped ? Pack.Content : null );
		if ( destination == null ) return result;
		var undo = destination.Snapshot();
		if ( !destination.Add( type, 1, data ) ) return result;
		if ( !Commit( undo ) ) { Push(); return TransferResult.Unavailable; }
		// Destroy peut être différé : désactivé tout de suite pour qu'une seconde demande soit refusée.
		item.GameObject.Enabled = false;
		item.GameObject.Destroy();
		Push();
		return TransferResult.Ok;
	}
}
