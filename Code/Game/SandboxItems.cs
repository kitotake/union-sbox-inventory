using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Sandbox;

namespace UnionInventory;

/// <summary>Adaptateur des objets natifs de s&amp;box : prefabs portant un BaseInventoryItem.</summary>
public sealed class SandboxItemProvider : IInventoryItemProvider
{
	public const string Id = "sbox";
	public const int MaxDataLength = 32768;

	/// <summary>L'inventaire natif n'a pas de poids : valeur appliquée en grammes.</summary>
	public static int DefaultWeight { get; set; } = 1000;

	public string ProviderId => Id;

	public static string ItemId( string prefabPath ) => $"{Id}:{prefabPath.ToLowerInvariant()}";

	public IEnumerable<ItemType> GetItems( Action<string> report )
	{
		foreach ( var file in ResourceLibrary.GetAll<PrefabFile>() )
		{
			var item = GameObject.GetPrefab( file.ResourcePath )?.GetComponent<BaseInventoryItem>( true );
			if ( item == null ) continue;
			if ( item is BaseAmmoPickup )
			{
				report( $"Munitions natives non prises en charge : {file.ResourcePath}." );
				continue;
			}
			yield return new ItemType( file.ResourcePath.ToLowerInvariant(), item.DisplayName, 1, DefaultWeight,
				IconPath: item.DisplayIcon?.ResourcePath ?? "", Category: "s&box", CanSplit: false );
		}
	}

	/// <summary>Recrée dans le monde un objet natif à partir de son état sérialisé. Hôte uniquement.</summary>
	public static bool TrySpawn( Scene scene, string data, Vector3 position )
	{
		GameObject spawned = null;
		try
		{
			if ( JsonNode.Parse( data ) is not JsonObject json ) return false;
			SceneUtility.MakeIdGuidsUnique( json );
			using ( scene.Push() )
			{
				spawned = new GameObject();
				spawned.Deserialize( json );
			}
			var item = spawned.GetComponent<BaseInventoryItem>( true );
			if ( !item.IsValid() || !item.CanBeDropped )
			{
				spawned.Destroy();
				return false;
			}
			spawned.Enabled = true;
			spawned.WorldPosition = position;
			if ( Networking.IsActive ) spawned.NetworkSpawn();
			return true;
		}
		catch ( Exception e )
		{
			if ( spawned.IsValid() ) spawned.Destroy();
			Log.Error( $"[inventory] Objet natif non restauré : {e.Message}" );
			return false;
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
		if ( union.IsValid() ) union.TakeNativeItem( item, this );
	}
}

public sealed partial class InventoryComponent
{
	/// <summary>Hôte uniquement. Range un objet natif posé dans le monde, avec son état.</summary>
	public TransferResult TakeNativeItem( BaseInventoryItem item, BaseInventoryComponent bridge )
	{
		if ( !Networking.IsHost || !item.IsValid() || item.GameObject.IsDestroyed || item.Inventory != null ||
			!item.CanPickup( bridge ) || Vector3.DistanceBetween( WorldPosition, item.WorldPosition ) > 180 )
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
		if ( destination == null || !destination.Add( type, 1, data ) ) return result;
		item.GameObject.Destroy();
		SaveCharacterChange();
		Push();
		return TransferResult.Ok;
	}
}
