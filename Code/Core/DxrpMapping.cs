using System;

namespace UnionInventory;

/// <summary>Données d'un équipement DXRP, lues dans la configuration du mode de jeu.</summary>
public sealed record DxrpEquipment( Guid AddonContentId, string Name, string Description, string IconPath,
	string Grouping, int? Price );

/// <summary>État d'une arme rangée : rendu tel quel à la sortie, sans recharge gratuite.</summary>
public sealed class DxrpEquipmentState
{
	public int? Ammo { get; set; }
	public int? ReserveAmmo { get; set; }
	public Guid MarketItemId { get; set; }
	public Guid SkinId { get; set; }
}

/// <summary>Traduction DXRP vers Union, sans dépendance au moteur.</summary>
public static class DxrpMapping
{
	public const string ProviderId = "dxrp";
	public const string EquipmentPrefix = "equipment/";

	public static string LocalId( Guid addonContentId ) => $"{EquipmentPrefix}{addonContentId:N}";
	public static string ItemId( Guid addonContentId ) => $"{ProviderId}:{LocalId( addonContentId )}";

	public const string EntityPrefix = "entity/";
	public static string EntityLocalId( Guid addonContentId ) => $"{EntityPrefix}{addonContentId:N}";
	public static string EntityItemId( Guid addonContentId ) => $"{ProviderId}:{EntityLocalId( addonContentId )}";

	/// <summary>Id d'un équipement DXRP.</summary>
	public static bool TryParse( string itemId, out Guid addonContentId ) => TryParse( itemId, EquipmentPrefix, out addonContentId );
	public static bool TryParseEntity( string itemId, out Guid addonContentId ) => TryParse( itemId, EntityPrefix, out addonContentId );

	static bool TryParse( string itemId, string kind, out Guid addonContentId )
	{
		addonContentId = Guid.Empty;
		var prefix = ProviderId + ":" + kind;
		return itemId != null && itemId.StartsWith( prefix, StringComparison.Ordinal )
			&& Guid.TryParse( itemId.Substring( prefix.Length ), out addonContentId );
	}

	/// <summary>DXRP n'a pas de poids : -1 (non défini), à compléter par l'exploitant.</summary>
	public static ItemType ToType( DxrpEquipment e ) => new( LocalId( e.AddonContentId ), e.Name, 1, -1,
		Usable: true, Description: e.Description ?? "", IconPath: e.IconPath ?? "",
		Category: string.IsNullOrWhiteSpace( e.Grouping ) ? "Équipement" : $"Équipement · {e.Grouping}",
		CanSplit: false, BuyPrice: e.Price );

	/// <summary>Entité neuve : l'utiliser la fait apparaître. Sans poids saisi, elle reste désactivée.</summary>
	public static ItemType ToEntityType( DxrpEquipment e ) => ToType( e ) with
	{
		Id = EntityLocalId( e.AddonContentId ),
		Category = string.IsNullOrWhiteSpace( e.Grouping ) ? "Entité" : $"Entité · {e.Grouping}"
	};
}
