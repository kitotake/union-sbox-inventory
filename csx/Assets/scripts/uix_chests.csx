using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

/// <summary>Coffre posé par un administrateur. Retiré, il reste dans la liste avec son contenu : on peut le remettre.</summary>
public class UixChestSpot
{
	public const int Personal = 0;
	public const int Public = 1;
	public const int Jobs = 2;

	public string Id { get; set; }
	public UixSellerSpot Place { get; set; }
	/// <summary>Personnel : chacun son contenu. Public et métiers : un contenu partagé.</summary>
	public int Access { get; set; }
	/// <summary>Métiers autorisés, par identifiant DXRP. Vide : personne.</summary>
	public List<string> JobIds { get; set; } = new List<string>();
	public bool Removed { get; set; }
}

public class UixChestFile
{
	public List<UixChestSpot> Chests { get; set; } = new List<UixChestSpot>();
}

public class UixJob
{
	public string Id { get; set; }
	public string Name { get; set; }
}

/// <summary>
/// Coffres de la carte, côté serveur : liste, contenus ouverts, personnages autorisés.
/// Tout changement de contenu est écrit aussitôt ; la mémoire peut donc être oubliée sans perte.
/// </summary>
public class UixChests
{
	public const int SlotCount = 24;
	public const int MaxWeight = 50000;
	public const int MaxChests = 100;

	readonly UixGame _game;
	/// <summary>null : chests.json est illisible. Aucun coffre, et rien n'est écrit par-dessus.</summary>
	readonly UixChestFile _file = UixStore.ReadChests();
	readonly Dictionary<string, GameObject> _objects = new Dictionary<string, GameObject>();
	readonly Dictionary<string, UixBag> _contents = new Dictionary<string, UixBag>();
	readonly HashSet<string> _bad = new HashSet<string>();

	public UixChests( UixGame game ) { _game = game; }

	/// <summary>Coffres de cette carte, y compris ceux qui ont été retirés.</summary>
	public List<UixChestSpot> Here()
	{
		var map = _game.MapName();
		return _file == null ? new List<UixChestSpot>() : _file.Chests.Where( x => x.Place.Map == map ).ToList();
	}

	public UixChestSpot Find( string id ) => Here().FirstOrDefault( x => x.Id == id );

	public string LabelOf( UixChestSpot spot )
	{
		if ( spot.Access == UixChestSpot.Personal ) return "Coffre personnel";
		if ( spot.Access == UixChestSpot.Public ) return "Coffre public";
		var names = _game.Jobs().Where( x => spot.JobIds.Contains( x.Id ) ).Select( x => x.Name ).ToList();
		if ( names.Count == 0 ) return "Coffre fermé";
		return "Coffre " + string.Join( ", ", names.Take( 2 ) ) + (names.Count > 2 ? "..." : "");
	}

	/// <summary>Recrée les coffres manquants de la carte, et retire ceux qui n'y sont plus.</summary>
	public void Sync()
	{
		var here = Here().Where( x => !x.Removed ).ToList();
		foreach ( var id in _objects.Keys.ToList() )
		{
			if ( here.Any( x => x.Id == id ) && _objects[id].IsValid() ) continue;
			if ( _objects[id].IsValid() ) _objects[id].Destroy();
			_objects.Remove( id );
		}
		foreach ( var spot in here )
		{
			if ( _objects.ContainsKey( spot.Id ) || _bad.Contains( spot.Id ) ) continue;
			var chest = _game.SpawnChest( spot.Place, LabelOf( spot ) );
			if ( chest.IsValid() ) _objects[spot.Id] = chest;
			else _bad.Add( spot.Id );
		}
	}

	public void RemoveAll()
	{
		foreach ( var chest in _objects.Values ) if ( chest.IsValid() ) chest.Destroy();
		_objects.Clear();
	}

	public bool CanOpen( long steamId, UixChestSpot spot )
	{
		if ( spot.Removed ) return false;
		if ( spot.Access != UixChestSpot.Jobs ) return true;
		var job = _game.JobOf( steamId );
		return !string.IsNullOrEmpty( job ) && spot.JobIds.Contains( job );
	}

	/// <summary>Contenu de ce coffre pour ce joueur. null : sauvegarde illisible, à ne surtout pas remplacer par un coffre vide.</summary>
	UixBag Content( UixChestSpot spot, long steamId )
	{
		bool personal = spot.Access == UixChestSpot.Personal;
		var key = personal ? $"{spot.Id}-{steamId}" : spot.Id;
		if ( _contents.TryGetValue( key, out var known ) ) return known;
		var slots = UixStore.ReadChest( key );
		if ( slots == null ) return null;
		var bag = new UixBag
		{
			Key = key, Chest = spot, Slots = slots,
			Tier = new UixPackTier { Id = "chest", Label = LabelOf( spot ), Slots = SlotCount, MaxWeight = MaxWeight }
		};
		_contents[key] = bag;
		return bag;
	}

	/// <summary>Ouvre le coffre que représente cet objet du monde. null : refus, avec sa raison.</summary>
	public UixBag Open( long steamId, GameObject target, out string refusal )
	{
		refusal = "Ce coffre n'est pas disponible.";
		var spot = Here().FirstOrDefault( x => _objects.TryGetValue( x.Id, out var chest ) && chest == target );
		if ( spot == null ) return null;
		if ( !CanOpen( steamId, spot ) ) { refusal = "Ce coffre ne t'est pas ouvert."; return null; }
		var bag = Content( spot, steamId );
		if ( bag == null ) { refusal = "Coffre illisible : préviens un administrateur."; return null; }
		bag.Target = target;
		return bag;
	}

	/// <summary>Objets que ce joueur a rangés dans les coffres de la carte.</summary>
	public List<UixStack> StoredBy( long steamId )
	{
		var found = new List<UixStack>();
		foreach ( var spot in Here() )
		{
			var bag = Content( spot, steamId );
			if ( bag != null ) found.AddRange( bag.Slots.Where( x => x != null && x.StoredBy == steamId ) );
		}
		return found;
	}

	/// <summary>Oublie les coffres personnels d'un joueur parti.</summary>
	public void Forget( long steamId )
	{
		foreach ( var key in _contents.Keys.Where( x => x.EndsWith( "-" + steamId ) ).ToList() )
		{
			_contents[key].Gone = true;
			_contents.Remove( key );
		}
	}

	// Ferme le coffre à ceux qui l'ont ouvert ; l'objet du monde est recréé par Sync.
	void Reset( UixChestSpot spot )
	{
		foreach ( var key in _contents.Keys.Where( x => _contents[x].Chest == spot ).ToList() )
		{
			_contents[key].Gone = true;
			_contents.Remove( key );
		}
		if ( _objects.TryGetValue( spot.Id, out var chest ) && chest.IsValid() ) chest.Destroy();
		_objects.Remove( spot.Id );
		_bad.Remove( spot.Id );
	}

	/// <summary>Nouveau coffre (id vide), ou coffre existant remis devant l'administrateur. Renvoie le résultat à afficher.</summary>
	public string Put( long steamId, string id )
	{
		bool isNew = string.IsNullOrEmpty( id );
		var spot = isNew ? null : Find( id );
		if ( _file == null || (!isNew && spot == null) ) return "Coffre impossible à placer.";
		if ( isNew && _file.Chests.Count >= MaxChests ) return "Nombre maximal de coffres atteint.";
		var place = _game.PlaceAhead( steamId );
		if ( place == null ) return "Pas de place devant toi.";
		if ( isNew )
		{
			spot = new UixChestSpot { Id = Guid.NewGuid().ToString( "N" ), Place = place };
			_file.Chests.Add( spot );
			if ( !UixStore.WriteChests( _file ) ) { _file.Chests.Remove( spot ); return "Coffre non enregistré."; }
		}
		else
		{
			var before = spot.Place;
			bool removed = spot.Removed;
			spot.Place = place;
			spot.Removed = false;
			if ( !UixStore.WriteChests( _file ) ) { spot.Place = before; spot.Removed = removed; return "Coffre non enregistré."; }
		}
		Reset( spot );
		Sync();
		if ( _bad.Contains( spot.Id ) ) return "Coffre enregistré, mais il n'a pas pu apparaître.";
		return isNew ? "Coffre placé" : "Coffre déplacé";
	}

	public string Remove( string id )
	{
		var spot = Find( id );
		if ( spot == null || spot.Removed ) return "Ce coffre n'existe plus.";
		spot.Removed = true;
		if ( !UixStore.WriteChests( _file ) ) { spot.Removed = false; return "Coffre non retiré."; }
		Reset( spot );
		Sync();
		return "Coffre retiré, son contenu est gardé";
	}

	/// <summary>Change l'accès, et ajoute ou retire un métier si jobId n'est pas vide.</summary>
	public string SetAccess( string id, int access, string jobId )
	{
		var spot = Find( id );
		if ( spot == null || access < UixChestSpot.Personal || access > UixChestSpot.Jobs ) return "Réglage impossible.";
		if ( !string.IsNullOrEmpty( jobId ) && !spot.JobIds.Contains( jobId ) && !_game.Jobs().Any( x => x.Id == jobId ) ) return "Métier inconnu.";
		int before = spot.Access;
		var jobs = spot.JobIds.ToList();
		spot.Access = access;
		if ( !string.IsNullOrEmpty( jobId ) && !spot.JobIds.Remove( jobId ) ) spot.JobIds.Add( jobId );
		if ( !UixStore.WriteChests( _file ) ) { spot.Access = before; spot.JobIds = jobs; return "Réglage non enregistré."; }
		Reset( spot );
		Sync();
		return LabelOf( spot );
	}
}
