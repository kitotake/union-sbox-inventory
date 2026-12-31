using System;
using System.Collections.Generic;
using System.Linq;

namespace UnionInventory;

/// <summary>Caractéristiques d'un modèle de sac. Valeurs par défaut provisoires, à équilibrer.</summary>
public sealed record BackpackDefinition( string Id, string Label, int Price, int Slots, int MaxWeight, bool Protected )
{
	public const string Basic = "basic";
	public const string Improved = "improved";
	public const string Premium = "premium";

	/// <summary>null si la liste est utilisable, sinon la première erreur.</summary>
	public static string Validate( IEnumerable<BackpackDefinition> definitions )
	{
		var ids = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var d in definitions )
		{
			if ( d == null || string.IsNullOrWhiteSpace( d.Id ) ) return "Modèle de sac sans Id.";
			if ( !ids.Add( d.Id ) ) return $"Modèle de sac en double : {d.Id}.";
			if ( d.Slots is <= 0 or > 200 || d.MaxWeight < 0 || d.Price < 0 ) return $"Modèle de sac invalide : {d.Id}.";
		}
		return ids.Contains( Basic ) ? null : "Le sac 'basic' doit être défini.";
	}

	public static BackpackDefinition[] Defaults( int basicMaxWeight = 15000 ) => new[]
	{
		new BackpackDefinition( Basic, "Sac de base", 1000, 6, basicMaxWeight, false ),
		new BackpackDefinition( Improved, "Sac amélioré", 8000, 12, 25000, false ),
		new BackpackDefinition( Premium, "Sac premium", 30000, 24, 40000, true )
	};
}

/// <summary>
/// Pont vers l'économie du gamemode, à implémenter par celui-ci. Les deux méthodes doivent être
/// idempotentes par <c>operation</c> : un même identifiant n'est débité et remboursé qu'une fois,
/// et Refund ne fait rien si l'opération n'a jamais été débitée.
/// </summary>
public interface IInventoryEconomy
{
	bool TryCharge( Guid operation, Guid character, long connection, int amount );
	void Refund( Guid operation, Guid character, long connection, int amount );
}

/// <summary>Le sac possédé par un personnage : modèle, identité, propriétaire et contenu.</summary>
public sealed class BackpackInstance
{
	readonly Dictionary<string, BackpackDefinition> _definitions;

	public BackpackDefinition Definition { get; private set; }
	public Guid InstanceId { get; private set; }
	/// <summary>Personnage propriétaire ; vide tant qu'aucun système de personnages n'est relié.</summary>
	public Guid Owner { get; set; }
	public Container Content { get; private set; }
	public bool Owned { get; private set; }
	public bool Equipped { get; private set; }
	public bool IsEmpty => Content.Slots.All( s => s == null );

	public BackpackInstance( IEnumerable<BackpackDefinition> definitions = null )
	{
		_definitions = new( StringComparer.Ordinal );
		foreach ( var d in definitions ?? BackpackDefinition.Defaults() )
			if ( d != null && !string.IsNullOrWhiteSpace( d.Id ) && d.Slots is > 0 and <= 200 && d.MaxWeight >= 0 && d.Price >= 0 )
				_definitions[d.Id] = d;
		Definition = Find( BackpackDefinition.Basic ) ?? throw new ArgumentException( "Le sac 'basic' doit être défini." );
		Content = new Container( Definition.Slots, Definition.MaxWeight );
	}

	public BackpackDefinition Find( string id ) => id != null && _definitions.TryGetValue( id, out var d ) ? d : null;

	public bool SetEquipped( bool equipped )
	{
		if ( equipped && !Owned ) return false;
		if ( !equipped && !IsEmpty ) return false;
		Equipped = equipped;
		return true;
	}

	public bool SetOwned( bool owned )
	{
		if ( !owned && !SetEquipped( false ) ) return false;
		if ( owned && !Owned ) InstanceId = Guid.NewGuid();
		if ( !owned ) Reset();
		Owned = owned;
		return true;
	}

	/// <summary>Peut-on passer à ce modèle sans rien perdre ?</summary>
	public TransferResult CheckReplace( BackpackDefinition next )
	{
		if ( next == null ) return TransferResult.Unavailable;
		if ( Owned && (next.Id == Definition.Id || (Definition.Protected && !next.Protected)) ) return TransferResult.Unavailable;
		if ( Content.Slots.Count( s => s != null ) > next.Slots ) return TransferResult.StackFull;
		if ( Content.Weight > next.MaxWeight ) return TransferResult.TooHeavy;
		return TransferResult.Ok;
	}

	/// <summary>Remplace le modèle en conservant toutes les piles, puis équipe le sac.</summary>
	public TransferResult Replace( BackpackDefinition next )
	{
		var check = CheckReplace( next );
		if ( check != TransferResult.Ok ) return check;
		var content = NewContent( next );
		int target = 0;
		foreach ( var stack in Content.Slots )
			if ( stack != null ) content.Slots[target++] = stack;
		Content = content;
		Definition = next;
		InstanceId = Guid.NewGuid();
		Owned = Equipped = true;
		return TransferResult.Ok;
	}

	/// <summary>Restitue un sac perdu avec son contenu, seulement si aucun sac n'est possédé. Tout ou rien.</summary>
	public TransferResult Restore( BackpackDefinition definition, IReadOnlyList<ItemStack> stacks )
	{
		if ( Owned || definition == null || stacks == null ) return TransferResult.Unavailable;
		if ( stacks.Count > definition.Slots ) return TransferResult.StackFull;
		if ( stacks.Any( s => s?.Type == null || s.Quantity <= 0 || s.Quantity > s.Type.MaxStack ) ) return TransferResult.InvalidQuantity;
		if ( stacks.Sum( s => (long)s.Type.Weight * s.Quantity ) > definition.MaxWeight ) return TransferResult.TooHeavy;
		var content = NewContent( definition );
		for ( int i = 0; i < stacks.Count; i++ )
			content.Slots[i] = new ItemStack { Type = stacks[i].Type, Quantity = stacks[i].Quantity, Data = stacks[i].Data };
		Definition = definition;
		Content = content;
		InstanceId = Guid.NewGuid();
		Owned = Equipped = true;
		return TransferResult.Ok;
	}

	/// <summary>Perte du sac (mort, vol...). null : aucun sac, ou sac protégé. Renvoie les piles perdues.</summary>
	public IReadOnlyList<ItemStack> Lose()
	{
		if ( !Owned || Definition.Protected ) return null;
		var lost = Content.Slots.Where( s => s != null ).ToList();
		Reset();
		Owned = Equipped = false;
		return lost;
	}

	void Reset()
	{
		Definition = Find( BackpackDefinition.Basic );
		Content = NewContent( Definition );
		InstanceId = Guid.Empty;
	}

	// Les révisions continuent de croître pour qu'une vue périmée soit toujours refusée.
	Container NewContent( BackpackDefinition definition ) => new( definition.Slots, definition.MaxWeight,
		Content.CaptureRevisions().DefaultIfEmpty( 0 ).Max() + 1 );

	/// <summary>Copie restaurable, pour annuler une opération dont la sauvegarde échoue.</summary>
	public Action Snapshot()
	{
		var (definition, id, content, owned, equipped) = (Definition, InstanceId, Content, Owned, Equipped);
		return () => (Definition, InstanceId, Content, Owned, Equipped) = (definition, id, content, owned, equipped);
	}

	public void Capture( CharacterInventoryData data )
	{
		data.Backpack = InventorySaveCodec.Capture( Content );
		data.BackpackOwned = Owned;
		data.BackpackEquipped = Equipped;
		data.BackpackTier = Definition.Id;
		data.BackpackInstanceId = InstanceId;
		data.BackpackOwner = Owner;
	}

	/// <summary>Charge une sauvegarde (version 1 : sac de base). En cas d'erreur, l'instance n'est pas modifiée.</summary>
	public bool TryRestore( CharacterInventoryData data, Func<string, ItemType> find, out string error )
	{
		var definition = Find( data.Version == 1 ? BackpackDefinition.Basic : data.BackpackTier );
		if ( definition == null ) { error = $"Modèle de sac inconnu : {data.BackpackTier}."; return false; }
		if ( data.BackpackEquipped && !data.BackpackOwned ) { error = "Sac équipé mais non possédé."; return false; }
		var saved = data.Backpack;
		if ( saved == null ) { error = "Contenu du sac absent."; return false; }
		// Capacité reconfigurée : on complète, ou on ne retire que des cases vides.
		if ( saved.Length != definition.Slots )
		{
			if ( saved.Skip( definition.Slots ).Any( x => x != null ) )
			{ error = "Le sac sauvegardé contient plus de cases que le modèle configuré."; return false; }
			var resized = new SavedStack[definition.Slots];
			Array.Copy( saved, resized, Math.Min( saved.Length, resized.Length ) );
			saved = resized;
		}
		if ( !InventorySaveCodec.TryRestore( saved, definition.Slots, definition.MaxWeight, find, out var content, out error, keepExcess: true ) )
			return false;
		if ( !data.BackpackEquipped && content.Slots.Any( s => s != null ) ) { error = "Sac non équipé avec contenu."; return false; }
		Definition = definition;
		Content = content;
		Owned = data.BackpackOwned;
		Equipped = data.BackpackEquipped;
		InstanceId = data.BackpackInstanceId != Guid.Empty ? data.BackpackInstanceId : Owned ? Guid.NewGuid() : Guid.Empty;
		Owner = data.BackpackOwner;
		return true;
	}
}
