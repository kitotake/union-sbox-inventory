using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace UnionInventory;

public sealed record GivePlayer( long SteamId, string Name, string SteamName );
public sealed record GiveItem( string Id, string Label );

/// <summary>Lecture de « /giveitem joueur objet quantité ». Error null : la demande est utilisable.</summary>
public sealed record GiveItemRequest( GivePlayer Target, GiveItem Item, int Quantity, string Error )
{
	static GiveItemRequest Fail( string error ) => new( null, null, 0, error );

	/// <summary>null : syntaxe incomplète, afficher l'aide.</summary>
	public static GiveItemRequest Parse( string[] args, long callerSteamId, IReadOnlyList<GivePlayer> players,
		IReadOnlyList<GiveItem> items )
	{
		if ( args == null || args.Length < 3 ) return null;
		if ( !int.TryParse( args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var quantity ) || quantity <= 0 )
			return Fail( $"Quantité invalide : {args[^1]} (entier supérieur à 0)." );

		// Noms de joueur et d'objet peuvent contenir des espaces : essayer chaque découpage.
		// Les noms exacts passent avant les débuts de nom.
		var splits = Splits( args, callerSteamId, players, items, false );
		if ( !splits.Any( x => x.Players.Count > 0 ) ) splits = Splits( args, callerSteamId, players, items, true );

		var withPlayer = splits.Where( x => x.Players.Count > 0 ).ToList();
		if ( withPlayer.Count == 0 ) return Fail( $"Joueur introuvable : {args[0]}" );
		var valid = withPlayer.Where( x => x.Items.Count > 0 ).ToList();
		if ( valid.Count == 0 ) return Fail( $"Objet introuvable : {withPlayer[0].ItemText}" );

		var targets = valid.SelectMany( x => x.Players ).Distinct().ToList();
		if ( targets.Count > 1 )
			return Fail( "Plusieurs joueurs correspondent, utilisez le SteamID : " +
				string.Join( ", ", targets.Select( x => $"{x.Name} ({x.SteamId})" ) ) );
		var found = valid.SelectMany( x => x.Items ).Distinct().ToList();
		if ( found.Count > 1 )
			return Fail( "Plusieurs objets correspondent, utilisez l'identifiant : " + string.Join( ", ", found.Select( x => x.Id ) ) );
		return new( targets[0], found[0], quantity, null );
	}

	static List<(List<GivePlayer> Players, List<GiveItem> Items, string ItemText)> Splits( string[] args, long caller,
		IReadOnlyList<GivePlayer> players, IReadOnlyList<GiveItem> items, bool prefix )
	{
		var result = new List<(List<GivePlayer>, List<GiveItem>, string)>();
		for ( int k = 1; k < args.Length - 1; k++ )
		{
			var itemText = string.Join( " ", args.Skip( k ).Take( args.Length - 1 - k ) );
			result.Add( (FindPlayers( string.Join( " ", args.Take( k ) ), caller, players, prefix ),
				FindItems( itemText, items ), itemText) );
		}
		return result;
	}

	static List<GivePlayer> FindPlayers( string text, long caller, IReadOnlyList<GivePlayer> players, bool prefix )
	{
		if ( text.Equals( "me", StringComparison.OrdinalIgnoreCase ) )
			return players.Where( x => x.SteamId == caller ).ToList();
		// Un SteamID64 ne désigne jamais un nom.
		if ( text.Length == 17 && long.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var id ) )
			return players.Where( x => x.SteamId == id ).ToList();
		bool Matches( string name ) => name != null && (prefix
			? name.StartsWith( text, StringComparison.OrdinalIgnoreCase )
			: name.Equals( text, StringComparison.OrdinalIgnoreCase ));
		return players.Where( x => Matches( x.Name ) || Matches( x.SteamName ) ).ToList();
	}

	static List<GiveItem> FindItems( string text, IReadOnlyList<GiveItem> items )
	{
		var byId = items.Where( x => x.Id.Equals( text, StringComparison.OrdinalIgnoreCase ) ).ToList();
		return byId.Count > 0 ? byId
			: items.Where( x => string.Equals( x.Label, text, StringComparison.OrdinalIgnoreCase ) ).ToList();
	}
}
