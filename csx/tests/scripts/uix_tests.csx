using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sandbox;

// Tests des règles, exécutés par Breen. DXRP est remplacé par UixFakeGame : voir README, « hors jeu ».

public class UixFakeWeapon
{
	public string Id;
	public int Ammo;
	public bool CanDrop = true;
}

public class UixFakePlayer
{
	public long SteamId;
	public bool Able = true;
	public List<UixFakeWeapon> Weapons = new List<UixFakeWeapon>();
	public UixFakeWeapon Held;
	public bool RefuseGive;
	public bool RefuseRemove;
	public bool NoRoom;
}

public class UixFakeGame : UixGame
{
	public Dictionary<long, UixFakePlayer> All = new Dictionary<long, UixFakePlayer>();
	public HashSet<string> Permissions = new HashSet<string>();
	public double Age = 300;
	public int Messages;

	public UixFakePlayer Join( long steamId )
	{
		var player = new UixFakePlayer { SteamId = steamId };
		All[steamId] = player;
		return player;
	}

	public void Give( long steamId, string id, int ammo )
	{
		var weapon = new UixFakeWeapon { Id = id, Ammo = ammo };
		All[steamId].Weapons.Add( weapon );
		All[steamId].Held = weapon;
	}

	UixFakeWeapon Of( long steamId, string id ) => All.ContainsKey( steamId ) ? All[steamId].Weapons.FirstOrDefault( x => x.Id == id ) : null;

	public override List<long> Players() => All.Keys.ToList();
	public override bool CanAct( long steamId ) => All.ContainsKey( steamId ) && All[steamId].Able;
	public override bool HasPermission( long steamId, string permission ) => Permissions.Contains( steamId + ":" + permission );
	public override void Notify( long steamId, string message, bool success ) { Messages++; }
	public override UixHeld Held( long steamId )
	{
		var held = All[steamId].Held;
		return held == null || !held.CanDrop ? null : new UixHeld { Id = held.Id, Label = held.Id, Data = held.Ammo.ToString() };
	}
	public override bool RemoveHeld( long steamId, string itemId )
	{
		var player = All[steamId];
		if ( player.RefuseRemove || player.Held == null || player.Held.Id != itemId ) return false;
		player.Weapons.Remove( player.Held );
		player.Held = null;
		return true;
	}
	public override bool Has( long steamId, string itemId ) => Of( steamId, itemId ) != null;
	public override bool Draw( long steamId, string itemId, string data )
	{
		var player = All[steamId];
		if ( player.RefuseGive || Has( steamId, itemId ) ) return false;
		player.Held = new UixFakeWeapon { Id = itemId, Ammo = int.Parse( data ), CanDrop = false };
		player.Weapons.Add( player.Held );
		return true;
	}
	public override string ReadDrawn( long steamId, string itemId )
	{
		var weapon = Of( steamId, itemId );
		return weapon == null || weapon.CanDrop ? null : weapon.Ammo.ToString();
	}
	public override bool Holster( long steamId, string itemId )
	{
		var weapon = Of( steamId, itemId );
		if ( weapon == null ) return true;
		if ( weapon.CanDrop || All[steamId].RefuseRemove ) return false;
		All[steamId].Weapons.Remove( weapon );
		if ( All[steamId].Held == weapon ) All[steamId].Held = null;
		return true;
	}
	public override bool RemoveLoose( long steamId, string itemId )
	{
		var weapon = Of( steamId, itemId );
		if ( weapon == null || !weapon.CanDrop ) return false;
		All[steamId].Weapons.Remove( weapon );
		return true;
	}
	public override double SnapshotAge() => Age;
	/// <summary>Objets posés au sol, avec celui qui les a jetés.</summary>
	public List<UixBag> Items = new List<UixBag>();
	public List<UixStack> Ground => Items.Select( x => x.Slots[0] ).ToList();
	public List<UixBag> Bags = new List<UixBag>();
	public override UixSellerSpot BagPlace( long steamId, bool thrown ) => All[steamId].NoRoom ? null : new UixSellerSpot { Map = Map, X = steamId, Yaw = thrown ? 90 : 0 };
	public override bool SpawnBag( UixBag bag )
	{
		(bag.Item ? Items : Bags).Add( bag );
		return true;
	}
	public override bool BagExists( UixBag bag ) => (bag.Item ? Items : Bags).Contains( bag );
	/// <summary>Tirage imposé : 0 fait tomber l'arme, 0.99 la garde.</summary>
	public double Dice;
	public override double Roll() => Dice;
	public HashSet<long> Far = new HashSet<long>();
	public override bool CanReach( long steamId, GameObject target ) => !Far.Contains( steamId );
	public override bool InHand( long steamId, string itemId ) => All[steamId].Held == Of( steamId, itemId );
	public override void TakeInHand( long steamId, string itemId ) { All[steamId].Held = Of( steamId, itemId ); }

	// --- Argent et vendeurs.
	public bool Open = true;
	public Dictionary<long, long> Banks = new Dictionary<long, long>();
	public Dictionary<long, long> Wallets = new Dictionary<long, long>();
	public bool RefuseCharge;
	/// <summary>Ce qui se passe pendant que DXRP traite le paiement.</summary>
	public Action During;
	public int Refunded;
	/// <summary>Secondes d'attente réelle avant chaque réponse, comme DXRP quand il appelle son API. 0 : réponse immédiate.</summary>
	public float Slow;
	public bool CrashCharge;
	public bool CrashCredit;
	public static async Task Pause( float seconds )
	{
		Task wait = TaskSource.Create( CancellationToken.None ).DelayRealtimeSeconds( seconds );
		await wait;
	}
	public string Map = "carte_a";
	public bool NoSpot;
	public List<GameObject> Sellers = new List<GameObject>();
	public override bool EconomyOpen() => Open;
	public override long Bank( long steamId ) => Banks.GetValueOrDefault( steamId );
	public override long Wallet( long steamId ) => Wallets.GetValueOrDefault( steamId );
	public override async Task<bool> Charge( long steamId, int amount, string reason, bool bank )
	{
		if ( Slow > 0 ) await Pause( Slow );
		if ( CrashCharge ) throw new InvalidOperationException( "panne simulée" );
		if ( During != null ) During();
		var from = bank ? Banks : Wallets;
		if ( RefuseCharge || from.GetValueOrDefault( steamId ) < amount ) return false;
		from[steamId] -= amount;
		return true;
	}
	public override async Task<bool> Credit( long steamId, int amount, string reason, bool bank )
	{
		if ( Slow > 0 ) await Pause( Slow );
		if ( CrashCredit ) throw new InvalidOperationException( "panne simulée" );
		var to = bank ? Banks : Wallets;
		to[steamId] = to.GetValueOrDefault( steamId ) + amount;
		Refunded += amount;
		return true;
	}
	public List<GameObject> Chests = new List<GameObject>();
	public Dictionary<long, string> Work = new Dictionary<long, string>();
	public override List<UixJob> Jobs() => new List<UixJob> { new UixJob { Id = "police", Name = "Policier" }, new UixJob { Id = "medic", Name = "Médecin" } };
	public override string JobOf( long steamId ) => Work.GetValueOrDefault( steamId );
	public override GameObject SpawnChest( UixSellerSpot place, string label )
	{
		var chest = new GameObject( true, label );
		Chests.Add( chest );
		return chest;
	}
	public override string MapName() => Map;
	public override UixSellerSpot PlaceAhead( long steamId ) => NoSpot ? null : new UixSellerSpot { Id = Guid.NewGuid().ToString(), Map = Map, X = 5 };
	public override GameObject SpawnSeller( UixSellerSpot spot )
	{
		var seller = new GameObject( true, spot.Id );
		Sellers.Add( seller );
		return seller;
	}
}

public class UixWorld
{
	public UixFakeGame Game = new UixFakeGame();
	public UixHost Host;
	public double Now = 100;
	public UixWorld() { Host = new UixHost( Game ); Advance(); }
	/// <summary>Ramasse le premier objet au sol, et le retire du monde si c'est fait.</summary>
	public bool Take( long id )
	{
		var item = Game.Items[0];
		if ( !Host.PickUpItem( id, item, Now ) ) return false;
		Game.Items.Remove( item );
		return true;
	}
	public void Advance() { Now += 10; Host.Tick( Now ); }
	public int Rev( long id ) => Host.Find( id ).Revision;
	public void Press( long id, int key ) { Now += 1; Host.EquipHand( id, key - 1, Rev( id ), Now ); }
	public void Store( long id ) { Now += 1; Host.StoreHeld( id, Rev( id ), Now ); }
	public UixSave Save( long id ) => Host.Find( id ).Save;
	int _request;
	public string Move( long id, int fromArea, int from, int toArea, int to, int count )
	{
		Now += 1; Host.Move( id, ++_request, Rev( id ), Now, fromArea, from, toArea, to, count );
		return Answer( id );
	}
	public string Drop( long id, int area, int index ) { Now += 1; Host.Drop( id, ++_request, Rev( id ), Now, area, index ); return Answer( id ); }
	public string Use( long id, int area, int index ) { Now += 1; Host.Use( id, ++_request, Rev( id ), Now, area, index ); return Answer( id ); }
	/// <summary>Comme DXRP : les armes du joueur sont retirées avant que les addons ne soient prévenus.</summary>
	public void Die( long id ) { Advance(); Game.All[id].Weapons.Clear(); Game.All[id].Held = null; Game.All[id].Able = false; Host.Died( id ); }
	public void Respawn( long id ) { Game.All[id].Able = true; Advance(); }
	public void Open( long id, UixBag bag ) { Now += 1; Host.OpenBag( id, bag, Now ); }
	public string DropPack( long id ) { Now += 1; Host.DropPack( id, ++_request, Rev( id ), Now ); return Answer( id ); }
	public string TakeBag( long id ) { Now += 1; Host.TakeBag( id, ++_request, Rev( id ), Now ); return Answer( id ); }
	string Answer( long id )
	{
		var view = Host.View( id );
		if ( view.Ack != _request ) throw new Exception( "demande sans réponse" );
		return view.Message;
	}
	/// <summary>Place directement une pile, hors des règles, pour préparer un test.</summary>
	public void Put( long id, int area, int index, string item, int count )
	{
		var known = Game.Catalog.Find( item );
		Host.Find( id ).Slots( area )[index] = new UixStack { Id = item, Label = known == null ? item : known.Label, Count = count, Data = known == null ? "1" : null };
	}
	public string Show( long id, int area )
	{
		var slots = Host.Find( id ).Slots( area );
		return slots == null ? "-" : string.Join( ",", slots.Select( x => x == null ? "." : x.Id + x.Count ) );
	}
	/// <summary>Redémarrage brutal : rien n'est sauvegardé en sortant, les joueurs reviennent sans arme.</summary>
	public void Crash()
	{
		var ids = Game.All.Keys.ToList();
		Game.All.Clear();
		foreach ( var id in ids ) Game.Join( id );
		Host = new UixHost( Game );
	}
	/// <summary>Exemplaires réels d'une arme : dans les cases, plus ceux que DXRP possède en propre.</summary>
	public int Total( long id, string weapon ) => Host.Find( id ).Everything().Count( x => x.Id == weapon ) + Game.Ground.Count( x => x.Id == weapon )
		+ Game.All[id].Weapons.Count( x => x.Id == weapon && x.CanDrop );
}

public static class UixTests
{
	static void Check( bool value, string message ) { if ( !value ) throw new Exception( message ); }
	static UixWorld Start( long id )
	{
		if ( FileSystem.Data.DirectoryExists( UixStore.Root ) ) FileSystem.Data.DeleteDirectory( UixStore.Root, true );
		var world = new UixWorld();
		world.Game.Join( id );
		world.Advance();
		return world;
	}
	static UixWorld WithGun( long id )
	{
		var world = Start( id );
		world.Game.Give( id, "ak", 17 );
		world.Store( id );
		return world;
	}

	public static void T01_nouveau_joueur_pret_et_sauvegarde()
	{
		var w = Start( 7 );
		Check( w.Host.View( 7 ).Ready, "inventaire prêt" );
		Check( UixStore.Load( 7 ).Status == UixLoad.Ok, "sauvegarde créée" );
	}
	public static void T02_ranger_puis_redemarrer_restitue_l_arme()
	{
		var w = WithGun( 7 );
		Check( w.Game.All[7].Weapons.Count == 0, "retirée de DXRP" );
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).Hands[0].Id == "ak" && w.Save( 7 ).Hands[0].Data == "17", "arme et munitions" );
	}
	public static void T03_chaque_steamid_a_son_inventaire()
	{
		var w = WithGun( 7 );
		w.Game.Join( 8 ); w.Advance();
		Check( w.Save( 8 ).Hands.All( x => x == null ), "le joueur 8 est vide" );
		Check( w.Save( 7 ).Hands[0] != null, "le joueur 7 garde son arme" );
	}
	public static void T04_aucune_action_avant_chargement()
	{
		var w = new UixWorld();
		w.Game.Join( 99 ); w.Game.Give( 99, "ak", 1 );
		w.Host.StoreHeld( 99, 1, 1000 );
		w.Host.EquipHand( 99, 0, 1, 1001 );
		Check( w.Host.Find( 99 ) == null && w.Game.All[99].Weapons.Count == 1, "rien ne bouge" );
		Check( !w.Host.View( 99 ).Ready, "vue fermée" );
	}
	public static void T05_sauvegarde_illisible_jamais_ecrasee()
	{
		var w = WithGun( 7 );
		var path = UixStore.PathFor( 7 );
		FileSystem.Data.WriteAllText( path + ".0", "abîmé" );
		FileSystem.Data.WriteAllText( path + ".1", "abîmé" );
		w.Crash(); w.Advance(); w.Advance(); w.Advance();
		Check( w.Host.Find( 7 ) == null, "inventaire verrouillé" );
		Check( w.Host.View( 7 ).Notice.Contains( "illisible" ), "joueur prévenu" );
		Check( FileSystem.Data.ReadAllText( path + ".0" ) == "abîmé" && FileSystem.Data.ReadAllText( path + ".1" ) == "abîmé", "fichiers intacts" );
	}
	public static void T06_une_copie_abimee_l_autre_sert()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 ); w.Press( 7, 1 );
		var path = UixStore.PathFor( 7 );
		FileSystem.Data.WriteAllText( path + ".0", "{" );
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).Hands[0].Id == "ak", "copie valide utilisée" );
	}
	public static void T07_touches_1_a_9()
	{
		var w = Start( 7 );
		for ( int i = 1; i <= 9; i++ ) { w.Game.Give( 7, "arme" + i, i ); w.Store( 7 ); }
		for ( int i = 1; i <= 9; i++ )
		{
			w.Press( 7, i );
			Check( w.Game.All[7].Held != null && w.Game.All[7].Held.Id == "arme" + i, "touche " + i + " sort la bonne arme" );
			Check( w.Game.All[7].Weapons.Count == 1, "une seule arme sortie" );
			Check( w.Save( 7 ).Drawn == i - 1, "case marquée" );
		}
		w.Press( 7, 9 );
		Check( w.Game.All[7].Weapons.Count == 0 && w.Save( 7 ).Drawn == -1, "même touche : rangée" );
		Check( w.Save( 7 ).Hands.All( x => x != null ), "neuf armes conservées" );
	}
	public static void T08_arme_en_main_non_jetable_donc_hors_instantane()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		Check( !w.Game.All[7].Held.CanDrop, "copie non jetable" );
		w.Store( 7 );
		Check( w.Total( 7, "ak" ) == 1, "elle ne peut pas être rangée une seconde fois" );
	}
	public static void T09_redemarrage_arme_en_main()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].Held.Ammo = 5;
		w.Advance();
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).Drawn == -1 && w.Save( 7 ).Hands[0].Data == "5", "de retour en case, munitions à jour" );
		Check( w.Total( 7, "ak" ) == 1, "un seul exemplaire" );
	}
	public static void T10_depart_arme_en_main()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].Held.Ammo = 3;
		w.Host.Close( 7 );
		w.Game.All.Remove( 7 );
		Check( w.Host.Find( 7 ) == null, "déchargé" );
		w.Game.Join( 7 ); w.Advance();
		Check( w.Save( 7 ).Hands[0].Data == "3", "munitions du départ conservées" );
	}
	public static void T11_mort_arme_en_main()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].Weapons.Clear(); w.Game.All[7].Held = null;
		w.Advance();
		Check( w.Save( 7 ).Drawn == -1 && w.Total( 7, "ak" ) == 1, "arme de retour en case" );
	}
	public static void T12_doublon_d_instantane_retire()
	{
		var w = WithGun( 7 );
		w.Crash();
		w.Game.Give( 7, "ak", 17 );
		w.Advance();
		Check( w.Total( 7, "ak" ) == 1, "l'exemplaire rendu par DXRP est retiré" );
	}
	public static void T13_second_exemplaire_legitime_conserve()
	{
		var w = WithGun( 7 );
		w.Save( 7 ).Hands[0].StoredUtc = DateTime.UtcNow.AddHours( -5.0 ).Ticks;
		w.Host.Find( 7 ).Dirty = true;
		w.Advance(); w.Crash();
		w.Game.Give( 7, "ak", 17 );
		w.Advance();
		Check( w.Total( 7, "ak" ) == 2, "rangée depuis longtemps : ce n'est pas un doublon" );
	}
	public static void T14_double_appui_perime_ignore()
	{
		var w = WithGun( 7 );
		int old = w.Rev( 7 );
		w.Host.EquipHand( 7, 0, old, w.Now + 1 );
		w.Host.EquipHand( 7, 0, old, w.Now + 1.1 );
		Check( w.Save( 7 ).Drawn == 0, "la seconde demande, périmée, est ignorée" );
	}
	public static void T15_ecriture_impossible_dxrp_garde_l_arme()
	{
		var w = Start( 7 );
		var path = UixStore.PathFor( 7 );
		FileSystem.Data.CreateDirectory( path + ".0" );
		w.Game.Give( 7, "ak", 17 );
		w.Store( 7 );
		Check( w.Game.All[7].Weapons.Count == 1 && w.Save( 7 ).Hands[0] == null, "rien n'a changé" );
	}
	public static void T16_retrait_dxrp_refuse_rangement_annule()
	{
		var w = Start( 7 );
		w.Game.Give( 7, "ak", 17 );
		w.Game.All[7].RefuseRemove = true;
		w.Store( 7 );
		Check( w.Total( 7, "ak" ) == 1, "pas de doublon" );
		Check( UixStore.Load( 7 ).Save.Hands[0] == null, "pas de doublon sur disque" );
	}
	public static void T17_don_refuse_arme_conservee()
	{
		var w = WithGun( 7 );
		w.Game.All[7].RefuseGive = true;
		w.Press( 7, 1 );
		Check( w.Save( 7 ).Drawn == -1 && w.Total( 7, "ak" ) == 1, "reste en case" );
	}
	public static void T18_meme_arme_deja_portee()
	{
		var w = WithGun( 7 );
		w.Game.Give( 7, "ak", 30 );
		w.Press( 7, 1 );
		Check( w.Save( 7 ).Drawn == -1 && w.Total( 7, "ak" ) == 2, "refus, les deux armes restent distinctes" );
	}
	public static void T19_inventaire_plein()
	{
		var w = Start( 7 );
		// Neuf mains, six poches, six places de sac.
		for ( int i = 1; i <= 21; i++ ) { w.Game.Give( 7, "arme" + i, i ); w.Store( 7 ); }
		Check( w.Host.Find( 7 ).Everything().Count == 21, "21 places utilisées" );
		w.Game.Give( 7, "ak", 1 ); w.Store( 7 );
		Check( w.Total( 7, "ak" ) == 1 && w.Game.All[7].Weapons.Count == 1, "arme laissée au joueur" );
	}
	public static void T20_joueur_mort_ou_menotte_bloque()
	{
		var w = WithGun( 7 );
		w.Game.All[7].Able = false;
		w.Press( 7, 1 );
		Check( w.Save( 7 ).Drawn == -1, "action refusée" );
	}
	public static void T21_limite_de_demandes()
	{
		var w = WithGun( 7 );
		for ( int i = 0; i < 30; i++ ) w.Host.EquipHand( 7, 0, w.Rev( 7 ), w.Now + 1 );
		Check( w.Rev( 7 ) <= 13, "au plus dix demandes en rafale" );
	}
	public static void T22_case_hors_limites()
	{
		var w = WithGun( 7 );
		w.Host.EquipHand( 7, -1, w.Rev( 7 ), w.Now + 1 );
		w.Host.EquipHand( 7, 9, w.Rev( 7 ), w.Now + 2 );
		Check( w.Save( 7 ).Drawn == -1, "ignoré" );
	}
	public static void T23_admin_refuse_sans_permission()
	{
		var w = WithGun( 7 );
		var view = w.Host.AdminView( 7, false );
		Check( !view.Allowed && view.Players.Count == 0, "aucune information envoyée" );
	}
	public static void T24_admin_accepte_puis_retire()
	{
		var w = WithGun( 7 );
		w.Game.Permissions.Add( "7:union-inventory.admin" );
		Check( w.Host.AdminView( 7, false ).Players.Count == 1, "liste reçue" );
		w.Game.Permissions.Clear();
		Check( !w.Host.AdminView( 7, false ).Allowed, "droit revérifié à chaque demande" );
	}
	public static void T25_fermeture_en_echec_rien_de_perdu()
	{
		var w = WithGun( 7 );
		var path = UixStore.PathFor( 7 );
		FileSystem.Data.DeleteFile( path + ".1" );
		FileSystem.Data.CreateDirectory( path + ".1" );
		w.Host.Close( 7 );
		Check( w.Host.Find( 7 ) != null, "gardé en mémoire" );
		FileSystem.Data.DeleteDirectory( path + ".1", true );
		w.Game.All.Remove( 7 );
		w.Advance();
		Check( w.Host.Find( 7 ) == null && UixStore.Load( 7 ).Save.Hands[0].Id == "ak", "écrit à la tentative suivante" );
	}
	public static void T26_cinq_cents_actions_au_hasard()
	{
		var w = Start( 7 );
		var random = new Random( 42 );
		for ( int i = 0; i < 4; i++ ) w.Game.Give( 7, "arme" + i, 10 );
		for ( int step = 0; step < 500; step++ )
		{
			var p = w.Game.All[7];
			int action = random.Next( 0, 8 );
			if ( action < 4 ) w.Press( 7, random.Next( 1, 10 ) );
			else if ( action < 6 )
			{
				var free = p.Weapons.Where( x => x.CanDrop ).ToList();
				if ( free.Count > 0 ) { p.Held = free[random.Next( 0, free.Count )]; w.Store( 7 ); }
			}
			else if ( action == 6 ) { p.RefuseGive = random.Next( 0, 2 ) == 0; p.RefuseRemove = random.Next( 0, 2 ) == 0; }
			else
			{
				// Redémarrage brutal. DXRP rend les armes qu'il possédait encore (instantané à jour).
				var own = p.Weapons.Where( x => x.CanDrop ).ToList();
				w.Advance(); w.Crash();
				w.Game.All[7].Weapons.AddRange( own );
				w.Advance();
			}
			for ( int i = 0; i < 4; i++ )
				Check( w.Total( 7, "arme" + i ) == 1, "étape " + step + " : arme" + i + " en " + w.Total( 7, "arme" + i ) + " exemplaire(s)" );
		}
	}

	// --- Poches, sac à dos, objets au sol.

	const int H = UixArea.Hands;
	const int P = UixArea.Pocket;
	const int B = UixArea.Pack;

	public static void T27_nouveau_joueur_a_poches_et_sac()
	{
		var w = Start( 7 );
		var v = w.Host.View( 7 );
		Check( v.Hands.Length == 9 && v.Pocket.Length == 6 && v.Pack != null && v.Pack.Length == 6, "9 mains, 6 poches, 6 places de sac" );
	}
	public static void T28_ancienne_sauvegarde_convertie_sans_perte()
	{
		var w = WithGun( 7 );
		var old = new UixSave { Version = 1, SteamId = 7, Hands = w.Save( 7 ).Hands };
		Check( UixStore.Write( 7, old ), "écriture de l'ancienne version" );
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).Version == 2 && w.Save( 7 ).Hands[0].Id == "ak" && w.Save( 7 ).Hands[0].Data == "17", "arme gardée" );
		Check( w.Save( 7 ).Pocket.Length == 6 && w.Save( 7 ).Pack.Length == 6, "poches et sac ajoutés" );
	}
	public static void T29_deplacer_et_redemarrer()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 3 );
		Check( w.Move( 7, P, 0, B, 4, 3 ) == "Objet déplacé", "accepté" );
		w.Crash(); w.Advance();
		Check( w.Show( 7, P ) == ".,.,.,.,.,." && w.Show( 7, B ) == ".,.,.,.,bread3,.", "position sauvegardée" );
	}
	public static void T30_separer_fusionner_echanger()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 5 ); w.Put( 7, P, 1, "water", 2 );
		w.Move( 7, P, 0, P, 2, 2 );
		Check( w.Show( 7, P ) == "bread3,water2,bread2,.,.,.", "séparé : " + w.Show( 7, P ) );
		w.Move( 7, P, 0, P, 1, 3 );
		Check( w.Show( 7, P ) == "water2,bread3,bread2,.,.,.", "échangé : " + w.Show( 7, P ) );
		w.Move( 7, P, 2, P, 1, 2 );
		Check( w.Show( 7, P ) == "water2,bread5,.,.,.,.", "fusionné : " + w.Show( 7, P ) );
		w.Put( 7, P, 3, "bread", 4 );
		Check( w.Move( 7, P, 3, P, 1, 4 ) == "Case pleine.", "pile pleine refusée" );
		w.Put( 7, P, 4, "bread", 3 );
		Check( w.Move( 7, P, 3, P, 4, 4 ).StartsWith( "Déplacé en partie" ) && w.Show( 7, P ) == "water2,bread5,.,bread2,bread5,.", "fusion partielle : " + w.Show( 7, P ) );
	}
	public static void T31_demandes_fausses_refusees()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 3 ); w.Put( 7, P, 1, "phone", 1 );
		var before = w.Show( 7, P );
		w.Move( 7, P, 0, P, 9, 3 ); w.Move( 7, P, -1, P, 2, 1 ); w.Move( 7, 8, 0, P, 2, 1 ); w.Move( 7, P, 0, P, 2, 0 );
		w.Move( 7, P, 0, P, 2, -5 ); w.Move( 7, P, 0, P, 2, 99 ); w.Move( 7, P, 0, P, 0, 3 ); w.Move( 7, P, 3, P, 2, 1 );
		w.Drop( 7, P, 5 ); w.Drop( 7, 8, 0 ); w.Use( 7, P, 17 );
		Check( w.Show( 7, P ) == before && w.Game.Ground.Count == 0, "rien n'a bougé" );
	}
	public static void T32_poids_des_poches_et_du_sac()
	{
		var w = Start( 7 );
		for ( int i = 0; i < 3; i++ ) w.Put( 7, B, i, "water", 10 );
		w.Put( 7, P, 0, "bread", 1 );
		Check( w.Host.View( 7 ).PackWeight == 15000, "15 kg dans le sac" );
		Check( w.Move( 7, P, 0, B, 5, 1 ) == "Poids maximal atteint.", "sac trop lourd" );
		for ( int i = 1; i < 5; i++ ) w.Put( 7, P, i, "water", 9 );
		Check( w.Host.View( 7 ).Weight == 18300, "mains et poches" );
		Check( w.Move( 7, B, 0, H, 0, 10 ).StartsWith( "Déplacé en partie : 3" ), "ce qui tient est déplacé" );
		Check( w.Move( 7, P, 1, H, 1, 9 ) == "Objet déplacé", "poches vers mains : même limite, toujours permis" );
		w.Game.Give( 7, "ak", 1 ); w.Store( 7 );
		Check( w.Show( 7, B ).Contains( "ak1" ), "mains et poches trop chargées : l'arme va dans le sac" );
		w.Game.Give( 7, "usp", 1 ); w.Store( 7 );
		Check( w.Game.All[7].Weapons.Count == 1 && w.Total( 7, "usp" ) == 1, "trop lourde partout : laissée au joueur" );
	}
	public static void T33_utiliser()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 2 ); w.Put( 7, P, 1, "phone", 1 ); w.Put( 7, P, 2, "backpack", 1 );
		w.Use( 7, P, 0 ); w.Use( 7, P, 1 );
		Check( w.Show( 7, P ).StartsWith( "bread1,phone1" ), "pain consommé, téléphone gardé" );
		Check( w.Use( 7, P, 2 ).Contains( "déjà" ) && w.Show( 7, P ).Contains( "backpack1" ), "un seul sac à la fois" );
		w.Save( 7 ).Pack = null;
		Check( w.Host.View( 7 ).Pack == null, "sans sac" );
		w.Move( 7, P, 0, B, 0, 1 );
		Check( w.Show( 7, P ).StartsWith( "bread1" ), "rien ne part dans un sac absent" );
		w.Use( 7, P, 2 );
		Check( w.Show( 7, B ) == ".,.,.,.,.,." && !w.Show( 7, P ).Contains( "backpack" ), "sac équipé" );
	}
	public static void T34_jeter_puis_ramasser()
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Put( 7, P, 0, "bread", 3 );
		Check( w.Drop( 7, P, 0 ) == "Objet jeté" && w.Game.Ground.Count == 1, "au sol" );
		w.Now += 1;
		Check( w.Take( 8 ), "ramassé par l'autre joueur" );
		Check( w.Show( 8, P ).StartsWith( "bread3" ) && UixStore.Load( 8 ).Save.Pocket[0].Count == 3, "enregistré" );
		Check( UixStore.Load( 7 ).Save.Pocket[0] == null, "plus chez le premier" );
	}
	public static void T35_jeter_sans_place_rend_l_objet()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 3 );
		w.Host.SaveAll();
		w.Game.All[7].NoRoom = true;
		Check( w.Drop( 7, P, 0 ).StartsWith( "Aucune place" ) && w.Show( 7, P ).StartsWith( "bread3" ), "rendu" );
		Check( UixStore.Load( 7 ).Save.Pocket[0].Count == 3, "rendu sur le disque aussi" );
	}
	public static void T36_jeter_l_arme_sortie_sans_doublon()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].Held.Ammo = 4;
		w.Drop( 7, H, 0 );
		Check( w.Game.All[7].Weapons.Count == 0 && w.Save( 7 ).Drawn == -1, "plus en main" );
		Check( w.Total( 7, "ak" ) == 1 && w.Game.Ground[0].Data == "4", "un exemplaire, munitions à jour" );
	}
	public static void T37_deplacer_l_arme_sortie()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Move( 7, H, 0, B, 0, 1 );
		Check( w.Game.All[7].Weapons.Count == 0 && w.Save( 7 ).Drawn == -1 && w.Show( 7, B ).StartsWith( "ak1" ), "rangée puis déplacée" );
		Check( w.Use( 7, B, 0 ).Contains( "case de main" ) && w.Game.All[7].Weapons.Count == 0, "ne sort pas depuis le sac" );
		w.Move( 7, B, 0, H, 5, 1 ); w.Use( 7, H, 5 );
		Check( w.Save( 7 ).Drawn == 5 && w.Total( 7, "ak" ) == 1, "ressort depuis une main" );
		w.Put( 7, P, 0, "bread", 1 );
		w.Move( 7, P, 0, H, 5, 1 );
		Check( w.Save( 7 ).Drawn == -1 && w.Show( 7, P ).StartsWith( "ak1" ) && w.Total( 7, "ak" ) == 1, "échange avec la case de l'arme sortie" );
	}
	public static void T38_arme_bloquee_rien_ne_bouge()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].RefuseRemove = true;
		w.Move( 7, H, 0, P, 0, 1 ); w.Drop( 7, H, 0 );
		Check( w.Save( 7 ).Drawn == 0 && w.Save( 7 ).Hands[0] != null && w.Game.Ground.Count == 0, "toujours dans sa case" );
	}
	public static void T39_ecriture_impossible_rien_ne_bouge()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 3 ); w.Put( 7, P, 1, "backpack", 1 );
		var stack = new UixStack { Id = "water", Label = "Eau", Count = 1 };
		FileSystem.Data.CreateDirectory( UixStore.PathFor( 7 ) + ".0" );
		var before = w.Show( 7, P );
		w.Move( 7, P, 0, B, 0, 2 ); w.Drop( 7, P, 0 ); w.Use( 7, P, 0 );
		w.Now += 1;
		Check( !w.Host.PickUp( 7, stack, 7, w.Now ), "ramassage refusé" );
		Check( w.Show( 7, P ) == before && w.Show( 7, B ) == ".,.,.,.,.,." && w.Game.Ground.Count == 0, "inventaire intact : " + w.Show( 7, P ) );
	}
	public static void T40_touche_sur_un_objet_range_l_arme()
	{
		var w = WithGun( 7 );
		w.Put( 7, H, 1, "bread", 1 );
		w.Press( 7, 2 );
		Check( w.Save( 7 ).Drawn == -1, "le pain ne se sort pas" );
		w.Press( 7, 1 ); w.Press( 7, 2 );
		Check( w.Save( 7 ).Drawn == -1 && w.Game.All[7].Weapons.Count == 0, "arme rangée" );
	}
	public static void T41_arme_sortie_reprise_apres_la_roue()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		w.Game.All[7].Held = null;
		w.Press( 7, 1 );
		Check( w.Save( 7 ).Drawn == 0 && w.Game.All[7].Held != null && w.Game.All[7].Held.Id == "ak", "reprise en main" );
		w.Press( 7, 1 );
		Check( w.Save( 7 ).Drawn == -1, "puis rangée" );
	}
	public static void T42_doublon_d_instantane_dans_le_sac()
	{
		var w = WithGun( 7 );
		w.Move( 7, H, 0, B, 2, 1 );
		w.Crash();
		w.Game.Give( 7, "ak", 17 );
		w.Advance();
		Check( w.Total( 7, "ak" ) == 1, "retiré même si l'arme est dans le sac" );
	}
	public static void T43_arme_ramassee_ne_retire_pas_celle_d_un_autre()
	{
		var w = WithGun( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Drop( 7, H, 0 );
		w.Now += 1;
		w.Take( 8 );
		w.Crash();
		w.Game.Give( 8, "ak", 30 );
		w.Advance();
		Check( w.Total( 8, "ak" ) == 2, "l'arme que le joueur 8 possédait déjà est conservée" );
	}
	public static void T44_joueur_bloque_et_vue_perimee()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "bread", 3 );
		w.Host.Move( 7, 900, w.Rev( 7 ) - 1, w.Now + 1, P, 0, P, 1, 3 );
		Check( w.Show( 7, P ).StartsWith( "bread3" ) && w.Host.View( 7 ).Ack == 900, "vue périmée refusée avec une réponse" );
		w.Game.All[7].Able = false;
		w.Move( 7, P, 0, P, 1, 3 ); w.Drop( 7, P, 0 ); w.Use( 7, P, 0 );
		Check( w.Show( 7, P ).StartsWith( "bread3" ) && !w.Host.PickUp( 7, new UixStack { Id = "water", Label = "Eau" }, 7, w.Now + 9 ), "mort ou menotté : rien" );
	}
	public static void T45_don_admin()
	{
		var w = Start( 7 );
		Check( !w.Host.AdminGive( 7, false, 7, "bread" ).Allowed && w.Show( 7, P ) == ".,.,.,.,.,.", "refusé sans permission" );
		w.Game.Permissions.Add( "7:union-inventory.admin" );
		w.Host.AdminGive( 7, false, 7, "bread" ); w.Host.AdminGive( 7, false, 7, "bread" );
		Check( w.Show( 7, P ).StartsWith( "bread2" ), "empilé" );
		w.Host.AdminGive( 7, false, 7, "inconnu" ); w.Host.AdminGive( 7, false, 99, "bread" );
		Check( w.Host.Find( 7 ).Everything().Count == 1, "objet ou joueur inconnu : rien" );
	}
	public static void T46_mille_actions_au_hasard_sans_perte()
	{
		var w = Start( 7 );
		var random = new Random( 7 );
		for ( int i = 0; i < 3; i++ ) { w.Game.Give( 7, "arme" + i, 10 ); w.Store( 7 ); }
		w.Put( 7, P, 0, "bread", 5 ); w.Put( 7, P, 1, "bread", 4 ); w.Put( 7, B, 0, "water", 10 ); w.Put( 7, B, 1, "water", 7 );
		for ( int step = 0; step < 1000; step++ )
		{
			var p = w.Game.All[7];
			int action = random.Next( 0, 12 );
			if ( action < 7 ) w.Move( 7, random.Next( 0, 3 ), random.Next( 0, 9 ), random.Next( 0, 3 ), random.Next( 0, 9 ), random.Next( 1, 6 ) );
			else if ( action < 9 ) w.Press( 7, random.Next( 1, 10 ) );
			else if ( action == 9 ) w.Drop( 7, random.Next( 0, 3 ), random.Next( 0, 9 ) );
			else if ( action == 10 && w.Game.Ground.Count > 0 )
			{
				w.Now += 1;
				w.Take( 7 );
			}
			else { p.RefuseGive = random.Next( 0, 3 ) == 0; p.RefuseRemove = random.Next( 0, 3 ) == 0; p.NoRoom = random.Next( 0, 3 ) == 0; }
			foreach ( var id in new[] { "bread", "water" } )
			{
				int count = w.Host.Find( 7 ).Everything().Concat( w.Game.Ground ).Where( x => x.Id == id ).Sum( x => x.Count );
				Check( count == (id == "bread" ? 9 : 17), "étape " + step + " : " + id + " = " + count );
			}
			for ( int i = 0; i < 3; i++ ) Check( w.Total( 7, "arme" + i ) == 1, "étape " + step + " : arme" + i );
			Check( p.Weapons.Count <= 1 && (w.Save( 7 ).Drawn >= 0) == (p.Weapons.Count == 1), "étape " + step + " : arme sortie cohérente" );
			var v = w.Host.View( 7 );
			Check( v.Weight <= v.MaxWeight && v.PackWeight <= v.PackMaxWeight, "étape " + step + " : poids" );
		}
	}

	// --- Trois sacs, mort, fouille, rareté.

	const int G = UixArea.Ground;

	static UixWorld Dead( long id )
	{
		var w = WithGun( id );
		w.Put( id, P, 0, "bread", 3 ); w.Put( id, B, 0, "water", 4 ); w.Put( id, B, 5, "phone", 1 );
		w.Game.Join( 8 );
		w.Press( id, 1 );
		w.Die( id );
		return w;
	}

	public static void T47_trois_modeles_de_sac()
	{
		var w = Start( 7 );
		w.Put( 7, B, 5, "water", 4 ); w.Put( 7, P, 0, "backpack_improved", 1 );
		Check( w.Use( 7, P, 0 ) == "Sac amélioré équipé", "amélioré" );
		var v = w.Host.View( 7 );
		Check( v.Pack.Length == 12 && v.PackMaxWeight == 25000 && v.PackLabel == "Sac amélioré", "12 places, 25 kg" );
		Check( w.Show( 7, B ).Contains( "water4" ) && w.Show( 7, P ).StartsWith( "backpack1" ), "contenu gardé, ancien sac rendu" );
		w.Put( 7, B, 11, "backpack_premium", 1 );
		w.Use( 7, B, 11 );
		v = w.Host.View( 7 );
		Check( v.Pack.Length == 24 && v.PackMaxWeight == 40000 && v.Pack[11].Id == "backpack_improved" && v.Pack[5].Count == 4, "24 places, 40 kg, changé depuis le sac lui-même" );
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).PackTier == "premium" && w.Save( 7 ).Pack.Length == 24, "relu après redémarrage" );
	}
	public static void T48_sac_trop_petit_refuse()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "backpack_premium", 1 ); w.Use( 7, P, 0 );
		for ( int i = 10; i < 17; i++ ) w.Put( 7, B, i, "phone", 1 );
		var before = w.Show( 7, B );
		Check( w.Use( 7, P, 0 ).Contains( "trop petit" ) && w.Show( 7, B ) == before && w.Show( 7, P ).StartsWith( "backpack1" ), "7 objets dans 6 places" );
		w.Put( 7, B, 16, "phone", 1 ); w.Save( 7 ).Pack[16] = null;
		Check( w.Use( 7, P, 0 ) == "Sac de base équipé" && w.Show( 7, B ) == "phone1,phone1,phone1,phone1,phone1,phone1", "6 objets regroupés" );
	}
	public static void T49_mort_arme_et_sac_tombent()
	{
		var w = Dead( 7 );
		Check( w.Game.Bags.Count == 1 && w.Game.Bags[0].Slots.Count( x => x != null ) == 2, "sac avec son contenu" );
		Check( w.Game.Ground.Count == 1 && w.Game.Ground[0].Id == "ak" && w.Game.Ground[0].Data == "17", "arme tombée avec ses munitions" );
		Check( w.Show( 7, H ).StartsWith( "." ) && w.Save( 7 ).Pack == null && w.Save( 7 ).Drawn == -1 && w.Show( 7, P ).StartsWith( "bread3" ), "poches gardées" );
		w.Crash(); w.Advance();
		Check( w.Save( 7 ).Pack == null && w.Save( 7 ).Hands[0] == null, "enregistré" );
	}
	public static void T50_mort_arme_gardee()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 ); w.Game.Dice = 0.5;
		w.Die( 7 );
		Check( w.Game.Ground.Count == 0 && w.Save( 7 ).Hands[0].Id == "ak" && w.Save( 7 ).Drawn == -1, "50 % : 0.5 garde l'arme" );
		Check( w.Game.Bags.Count == 1, "le sac tombe quand même" );
		w.Respawn( 7 ); w.Press( 7, 1 ); w.Game.Dice = 0.49; w.Die( 7 );
		Check( w.Game.Ground.Count == 1 && w.Game.Bags.Count == 1, "0.49 la fait tomber ; pas de deuxième sac" );
	}
	public static void T51_mort_arme_rangee_ou_a_la_ceinture_gardee()
	{
		var w = WithGun( 7 );
		w.Die( 7 );
		Check( w.Game.Ground.Count == 0 && w.Total( 7, "ak" ) == 1, "arme dans sa case : gardée" );
		w.Respawn( 7 ); w.Press( 7, 1 ); w.Game.All[7].Held = null;
		w.Die( 7 );
		Check( w.Game.Ground.Count == 0 && w.Total( 7, "ak" ) == 1, "sortie mais pas tenue : gardée" );
	}
	public static void T52_mort_rien_ne_se_perd_si_rien_ne_peut_tomber()
	{
		var w = WithGun( 7 );
		w.Put( 7, B, 0, "water", 4 );
		w.Press( 7, 1 ); w.Game.All[7].NoRoom = true;
		w.Die( 7 );
		Check( w.Show( 7, B ).StartsWith( "water4" ) && w.Total( 7, "ak" ) == 1 && UixStore.Load( 7 ).Save.Pack[0].Count == 4, "rendu" );
		w.Game.All[7].NoRoom = false; w.Respawn( 7 ); w.Press( 7, 1 );
		FileSystem.Data.DeleteFile( UixStore.PathFor( 7 ) + ".0" ); FileSystem.Data.DeleteFile( UixStore.PathFor( 7 ) + ".1" );
		FileSystem.Data.CreateDirectory( UixStore.PathFor( 7 ) + ".1" );
		w.Die( 7 );
		Check( w.Game.Bags.Count == 0 && w.Game.Ground.Count == 0 && w.Show( 7, B ).StartsWith( "water4" ) && w.Total( 7, "ak" ) == 1, "écriture impossible : rien ne tombe" );
	}
	public static void T53_fouiller_un_sac()
	{
		var w = Dead( 7 );
		var bag = w.Game.Bags[0];
		w.Open( 8, bag );
		var v = w.Host.View( 8 );
		Check( v.Ground.Length == 6 && v.Ground[0].Count == 4 && v.GroundLabel == "Sac de base" && v.GroundWeight == 2180, "contenu visible" );
		w.Move( 8, G, 0, P, 2, 3 );
		Check( w.Show( 8, P ).Contains( "water3" ) && bag.Slots[0].Count == 1, "pris en partie" );
		Check( w.Use( 8, G, 5 ) == "Téléphone pris" && bag.Slots[5] == null, "pris d'un double-clic" );
		w.Put( 8, P, 5, "bread", 2 ); w.Move( 8, P, 5, G, 3, 2 );
		Check( bag.Slots[3].Count == 2 && w.Show( 8, P ).EndsWith( "." ), "on peut aussi y déposer" );
		w.Drop( 8, G, 3 );
		Check( bag.Slots[3] != null, "jeter depuis un sac au sol est refusé" );
		Check( w.TakeBag( 8 ).Contains( "déjà" ), "il porte déjà un sac" );
		w.Host.CloseBag( 8 );
		Check( w.Host.View( 8 ).Ground == null && w.Use( 8, G, 3 ) == "Action impossible.", "refermé" );
	}
	public static void T54_ramasser_le_sac_entier()
	{
		var w = Dead( 7 );
		var bag = w.Game.Bags[0];
		w.Respawn( 7 );
		w.Open( 8, bag ); w.Open( 7, bag );
		Check( w.TakeBag( 7 ) == "Sac de base ramassé" && w.Show( 7, B ) == "water4,.,.,.,.,phone1", "récupéré par son propriétaire" );
		Check( bag.Gone && w.Host.View( 8 ).Ground == null, "fermé chez l'autre joueur" );
		w.Open( 8, bag );
		Check( w.Host.View( 8 ).Ground == null, "plus ouvrable" );
		w.Crash(); w.Advance();
		Check( w.Show( 7, B ) == "water4,.,.,.,.,phone1", "enregistré" );
	}
	public static void T55_deux_fouilleurs_sans_doublon()
	{
		var w = Dead( 7 );
		var bag = w.Game.Bags[0];
		w.Game.Join( 9 ); w.Advance();
		w.Open( 8, bag ); w.Open( 9, bag );
		int old = w.Rev( 9 );
		w.Use( 8, G, 0 );
		w.Now += 1; w.Host.Use( 9, 555, old, w.Now, G, 0 );
		Check( w.Show( 8, P ).StartsWith( "water4" ) && w.Show( 9, P ) == ".,.,.,.,.,.", "un seul l'obtient" );
		Check( w.Host.View( 9 ).Ground[0] == null, "l'autre voit la case vide" );
	}
	public static void T56_fouille_fermee_en_s_eloignant()
	{
		var w = Dead( 7 );
		var bag = w.Game.Bags[0];
		w.Game.Far.Add( 8 ); w.Open( 8, bag );
		Check( w.Host.View( 8 ).Ground == null, "trop loin pour ouvrir" );
		w.Game.Far.Clear(); w.Open( 8, bag ); w.Game.Far.Add( 8 );
		w.Use( 8, G, 0 );
		Check( bag.Slots[0] != null && w.Host.View( 8 ).Ground == null, "trop loin pour prendre" );
		w.Game.Far.Clear(); w.Open( 8, bag ); w.Game.All[8].Able = false; w.Advance();
		Check( w.Host.View( 8 ).Ground == null, "menotté : fermé" );
		w.Game.All[8].Able = true; w.Open( 8, bag ); bag.Gone = true; w.Advance();
		Check( w.Host.View( 8 ).Ground == null, "sac disparu : fermé" );
	}
	public static void T57_fouille_ecriture_impossible()
	{
		var w = Dead( 7 );
		var bag = w.Game.Bags[0];
		w.Open( 8, bag );
		FileSystem.Data.CreateDirectory( UixStore.PathFor( 8 ) + ".0" );
		w.Use( 8, G, 0 ); w.Move( 8, G, 5, P, 0, 1 );
		w.Save( 8 ).Pack = null; w.TakeBag( 8 );
		Check( bag.Slots[0].Count == 4 && bag.Slots[5] != null && !bag.Gone && w.Show( 8, P ) == ".,.,.,.,.,." && w.Save( 8 ).Pack == null, "le sac reste complet" );
	}
	public static void T58_arme_prise_dans_un_sac_ne_vise_pas_l_autre_joueur()
	{
		var w = WithGun( 7 );
		w.Move( 7, H, 0, B, 0, 1 );
		w.Game.Join( 8 ); w.Advance(); w.Die( 7 );
		w.Open( 8, w.Game.Bags[0] ); w.Use( 8, G, 0 );
		Check( w.Save( 8 ).Hands[0].Id == "ak" && w.Save( 8 ).Hands[0].StoredUtc == 0, "arme prise" );
	}
	public static void T59_rarete_et_legalite()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "backpack_premium", 1 ); w.Put( 7, P, 1, "radio", 1 );
		var v = w.Host.View( 7 );
		Check( v.Pocket[0].Rarity == 4 && v.Pocket[1].Rarity == 0 && !v.Pocket[1].Illegal, "valeurs de départ" );
		w.Host.AdminSetInfo( 7, false, "radio", 3, true );
		Check( w.Host.View( 7 ).Pocket[1].Rarity == 0, "refusé sans permission" );
		w.Host.AdminSetInfo( 7, true, "radio", 3, true ); w.Host.AdminSetInfo( 7, true, "radio", 5, true ); w.Host.AdminSetInfo( 7, true, "inconnu", 1, true );
		v = w.Host.View( 7 );
		Check( v.Pocket[1].Rarity == 3 && v.Pocket[1].Illegal, "réglé" );
		w.Game = new UixFakeGame(); w.Game.Join( 7 ); w.Host = new UixHost( w.Game ); w.Advance();
		Check( w.Host.AdminView( 7, true ).Items.First( x => x.Id == "radio" ).Rarity == 3, "gardé après redémarrage" );
		Check( UixRarity.Name( 3 ) == "Épique" && UixRarity.Name( 0 ) == "Commun", "noms" );
	}
	public static void T60_morts_et_fouilles_au_hasard_sans_perte()
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		var random = new Random( 11 );
		for ( int i = 0; i < 2; i++ ) { w.Game.Give( 7, "arme" + i, 10 ); w.Store( 7 ); }
		w.Put( 7, B, 0, "water", 9 ); w.Put( 8, B, 2, "water", 6 );
		for ( int step = 0; step < 600; step++ )
		{
			long id = random.Next( 7, 9 );
			w.Game.Dice = random.NextDouble();
			w.Game.All[id].NoRoom = random.Next( 0, 4 ) == 0;
			int action = random.Next( 0, 12 );
			if ( action < 5 ) w.Move( id, random.Next( 0, 4 ), random.Next( 0, 9 ), random.Next( 0, 4 ), random.Next( 0, 9 ), random.Next( 1, 5 ) );
			else if ( action == 5 ) w.Press( id, random.Next( 1, 10 ) );
			else if ( action == 6 && random.Next( 0, 3 ) == 0 ) { w.Die( id ); w.Respawn( id ); }
			else if ( action == 7 ) w.TakeBag( id );
			else if ( action == 8 && w.Game.Ground.Count > 0 ) { w.Now += 1; w.Take( id ); }
			else if ( action > 8 && w.Game.Bags.Count > 0 ) w.Open( id, w.Game.Bags[random.Next( 0, w.Game.Bags.Count )] );
			w.Game.Bags.RemoveAll( x => x.Gone );
			var all = w.Host.Find( 7 ).Everything().Concat( w.Host.Find( 8 ).Everything() ).Concat( w.Game.Ground )
				.Concat( w.Game.Bags.SelectMany( x => x.Slots ).Where( x => x != null ) ).ToList();
			Check( all.Where( x => x.Id == "water" ).Sum( x => x.Count ) == 15, "étape " + step + " : eau" );
			for ( int i = 0; i < 2; i++ ) Check( all.Count( x => x.Id == "arme" + i ) == 1, "étape " + step + " : arme" + i );
			int packs = w.Game.Bags.Count + (w.Save( 7 ).Pack == null ? 0 : 1) + (w.Save( 8 ).Pack == null ? 0 : 1);
			Check( packs == 2, "étape " + step + " : " + packs + " sacs" );
		}
	}

	// --- Vendeur.

	static UixWorld Shop( long id )
	{
		var w = Start( id );
		w.Host.AdminPlaceSeller( id, true, "" );
		w.Now += 1;
		w.Host.OpenShop( id, w.Game.Sellers[0], w.Now );
		return w;
	}
	static string Buy( UixWorld w, long id, string item, int count, bool card )
	{
		w.Now += 1;
		var offer = w.Host.View( id ).Shop == null ? null : w.Host.View( id ).Shop.Offers.FirstOrDefault( x => x.Item.Id == item );
		_ = w.Host.Buy( id, 500, w.Rev( id ), w.Now, item, count, offer == null ? 1 : offer.Price, card );
		return w.Host.Find( id ).Message;
	}
	static int CountOf( UixWorld w, long id, string item ) => w.Host.Find( id ).Everything().Where( x => x.Id == item ).Sum( x => x.Count );
	static bool Alive( GameObject seller )
	{
		Game.ActiveScene.ProcessDeletes();
		return seller.IsValid();
	}
	static void InScene( Action test )
	{
		var scene = new Scene();
		using ( scene.Push() ) test();
	}

	public static void T61_etal_et_prix() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 90; w.Game.Wallets[7] = 20; w.Put( 7, P, 0, "cash", 5 );
		var shop = w.Host.View( 7 ).Shop;
		Check( shop.Cash == 25 && shop.Bank == 90, "argent montré" );
		Check( shop.Offers.First( x => x.Item.Id == "backpack" ).Price == 1000 && shop.Offers.First( x => x.Item.Id == "backpack_improved" ).Price == 8000 && shop.Offers.First( x => x.Item.Id == "backpack_premium" ).Price == 30000, "prix des sacs" );
		Check( !shop.Offers.Any( x => x.Item.Id == "cash" || x.Item.Id == "dirty_money" || x.Item.Id == "bankcard" || x.Item.Id == "keys" ), "jamais d'argent en vente" );
		w.Game.Far.Add( 7 ); w.Advance();
		Check( w.Host.View( 7 ).Shop == null, "fermé en s'éloignant" );
		Check( Buy( w, 7, "water", 1, true ) == "Achat impossible." && w.Game.Banks[7] == 90, "pas d'achat de loin" );
	} );
	// --- Marché noir.

	const string Mag = "up9_chargeur_long";
	static UixWorld BlackShop( long id )
	{
		var w = Start( id );
		w.Host.AdminPlaceBlackMarket( id, true );
		w.Now += 1;
		w.Host.OpenShop( id, w.Game.Sellers[0], w.Now );
		return w;
	}
	static string BuyDirty( UixWorld w, long id, string item, int count )
	{
		w.Now += 1;
		var offer = w.Host.View( id ).Shop == null ? null : w.Host.View( id ).Shop.Offers.FirstOrDefault( x => x.Item.Id == item );
		_ = w.Host.BuyDirty( id, 500, w.Rev( id ), w.Now, item, count, offer == null ? 1 : offer.Price );
		return w.Host.Find( id ).Message;
	}
	public static void T95_marche_noir_etal_separe() => InScene( () =>
	{
		var w = BlackShop( 7 );
		w.Game.Wallets[7] = 20; w.Put( 7, P, 0, "cash", 5 ); w.Put( 7, P, 1, "dirty_money", 300 );
		var shop = w.Host.View( 7 ).Shop;
		Check( shop.Black && shop.Dirty == 300 && shop.Cash == 25, "argent montré" );
		Check( shop.Offers.Count == 1 && shop.Offers[0].Item.Id == Mag && shop.Offers[0].Item.Illegal && shop.Offers[0].Price == 2500, "seulement les accessoires, illégaux" );
		w = Shop( 7 );
		shop = w.Host.View( 7 ).Shop;
		Check( !shop.Black && shop.Offers.Count > 0 && !shop.Offers.Any( x => x.Item.Id == Mag ), "pas chez le vendeur normal" );
		w.Game.Banks[7] = 90000;
		Check( Buy( w, 7, Mag, 1, true ) == "Achat impossible." && w.Game.Banks[7] == 90000, "demande truquée" );
	} );
	public static void T96_marche_noir_liquide_ou_argent_sale() => InScene( () =>
	{
		var w = BlackShop( 7 );
		w.Game.Banks[7] = 90000; w.Game.Wallets[7] = 2400; w.Put( 7, P, 0, "cash", 200 ); w.Put( 7, P, 1, "dirty_money", 5100 );
		Check( BuyDirty( w, 7, Mag, 2 ) == "Acheté : 2 x Chargeur long UP-9" && CountOf( w, 7, "dirty_money" ) == 100 && CountOf( w, 7, Mag ) == 2, "argent sale" );
		Check( w.Game.Wallets[7] == 2400 && CountOf( w, 7, "cash" ) == 200 && w.Game.Banks[7] == 90000, "rien d'autre débité" );
		Check( BuyDirty( w, 7, Mag, 1 ) == "Pas assez d'argent sale." && CountOf( w, 7, "dirty_money" ) == 100, "trop cher, rien complété avec du liquide" );
		Check( Buy( w, 7, Mag, 1, true ) == "Le marché noir ne prend pas la carte." && w.Game.Banks[7] == 90000, "jamais la banque" );
		Check( Buy( w, 7, Mag, 1, false ) == "Acheté : Chargeur long UP-9" && CountOf( w, 7, "cash" ) == 0 && w.Game.Wallets[7] == 100 && CountOf( w, 7, "dirty_money" ) == 100, "liquide" );
		Check( BuyDirty( w, 7, "water", 1 ) == "Achat impossible.", "article du vendeur normal" );
		var again = new UixHost( w.Game ); again.Tick( 900 );
		Check( again.Find( 7 ).Everything().Where( x => x.Id == Mag ).Sum( x => x.Count ) == 3, "achats enregistrés" );
		w = Shop( 7 ); w.Put( 7, P, 2, "dirty_money", 500 ); int before = CountOf( w, 7, "dirty_money" );
		Check( BuyDirty( w, 7, "water", 1 ) == "Achat impossible." && CountOf( w, 7, "dirty_money" ) == before, "le vendeur normal refuse l'argent sale" );
	} );
	public static void T97_marche_noir_place_et_garde() => InScene( () =>
	{
		var w = Start( 7 );
		Check( !w.Host.AdminPlaceBlackMarket( 7, false ).Allowed && w.Game.Sellers.Count == 0, "refusé sans permission" );
		w.Host.AdminPlaceSeller( 7, true, "" );
		var view = w.Host.AdminPlaceBlackMarket( 7, true );
		Check( view.Notice == "Marché noir placé" && view.Sellers.Count( x => x.Black ) == 1 && view.Sellers.Count == 2, "placé à côté du vendeur" );
		view = w.Host.AdminPlaceSeller( 7, true, view.Sellers.First( x => x.Black ).Id );
		Check( view.Sellers.Count( x => x.Black ) == 1 && view.Sellers.Count == 2, "reste un marché noir une fois déplacé" );
		w.Host = new UixHost( w.Game ); w.Advance();
		Check( w.Host.AdminView( 7, true ).Sellers.Count( x => x.Black ) == 1, "revient après redémarrage" );
	} );
	public static void T62_payer_par_la_banque_et_en_liquide() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 100; w.Game.Wallets[7] = 30; w.Put( 7, P, 0, "cash", 15 );
		Check( Buy( w, 7, "water", 3, true ) == "Acheté : 3 x Eau" && w.Game.Banks[7] == 70 && CountOf( w, 7, "water" ) == 3, "banque" );
		Check( Buy( w, 7, "water", 4, false ) == "Acheté : 4 x Eau" && CountOf( w, 7, "cash" ) == 0 && w.Game.Wallets[7] == 5, "billets d'abord, portefeuille ensuite" );
		Check( Buy( w, 7, "water", 1, false ) == "Pas assez de liquide." && w.Game.Wallets[7] == 5, "trop cher" );
		Check( Buy( w, 7, "water", 11, true ) == "Achat impossible." && Buy( w, 7, "water", -3, true ) == "Achat impossible." && Buy( w, 7, "cash", 1, true ) == "Achat impossible.", "demandes truquées" );
		Check( w.Game.Banks[7] == 70 && CountOf( w, 7, "water" ) == 7, "rien d'autre débité" );
		var again = new UixHost( w.Game ); again.Tick( 900 );
		Check( again.Find( 7 ).Everything().Where( x => x.Id == "water" ).Sum( x => x.Count ) == 7, "achat enregistré" );
	} );
	public static void T63_sac_achete_equipe_si_aucun() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 40000;
		w.Save( 7 ).Pack = null; w.Save( 7 ).PackTier = null;
		Check( Buy( w, 7, "backpack_improved", 1, true ) == "Acheté et équipé : Sac amélioré" && w.Save( 7 ).Pack.Length == 12 && CountOf( w, 7, "backpack_improved" ) == 0, "équipé" );
		Check( Buy( w, 7, "backpack_premium", 1, true ) == "Acheté : Sac premium" && w.Save( 7 ).Pack.Length == 12 && CountOf( w, 7, "backpack_premium" ) == 1, "rangé si un sac est porté" );
		Check( w.Game.Banks[7] == 2000, "débité" );
	} );
	public static void T64_sans_place_rien_n_est_debite() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 5000;
		for ( int a = 0; a < 3; a++ ) for ( int i = 0; i < w.Host.Find( 7 ).Slots( a ).Length; i++ ) w.Put( 7, a, i, "keys", 1 );
		Check( Buy( w, 7, "water", 1, true ) == "Inventaire plein." && w.Game.Banks[7] == 5000, "refusé avant de payer" );
	} );
	public static void T65_paiement_refuse_ou_rembourse() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 100;
		w.Game.RefuseCharge = true;
		Check( Buy( w, 7, "water", 1, true ) == "Paiement refusé." && CountOf( w, 7, "water" ) == 0, "refus de DXRP" );
		w.Game.RefuseCharge = false;
		// L'inventaire se remplit pendant que le paiement est traité.
		w.Game.During = () => { for ( int a = 0; a < 3; a++ ) for ( int i = 0; i < w.Host.Find( 7 ).Slots( a ).Length; i++ ) w.Put( 7, a, i, "keys", 1 ); };
		Check( Buy( w, 7, "water", 2, true ) == "Inventaire plein." && w.Game.Banks[7] == 100 && w.Game.Refunded == 20, "remboursé" );
		// Le joueur part pendant le paiement.
		w = Shop( 8 ); w.Game.Banks[8] = 100;
		w.Game.During = () => { w.Game.All.Remove( 8 ); w.Host.Close( 8 ); };
		w.Now += 1;
		_ = w.Host.Buy( 8, 1, w.Rev( 8 ), w.Now, "water", 2, 10, true );
		Check( w.Game.Banks[8] == 100 && w.Game.Refunded == 20, "remboursé après son départ" );
	} );
	public static void T66_prix_dans_F7() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 1000;
		w.Host.AdminSetPrice( 7, false, "water", 1 );
		Check( w.Host.View( 7 ).Shop.Offers.First( x => x.Item.Id == "water" ).Price == 10, "refusé sans permission" );
		w.Host.AdminSetPrice( 7, true, "water", 25 ); w.Host.AdminSetPrice( 7, true, "water", -5 ); w.Host.AdminSetPrice( 7, true, "cash", 5 ); w.Host.AdminSetPrice( 7, true, "bread", 0 ); w.Host.AdminSetPrice( 7, true, "keys", 40 );
		var offers = w.Host.View( 7 ).Shop.Offers;
		Check( offers.First( x => x.Item.Id == "water" ).Price == 25 && !offers.Any( x => x.Item.Id == "bread" || x.Item.Id == "cash" ) && offers.Any( x => x.Item.Id == "keys" ), "étal à jour" );
		w.Now += 1;
		_ = w.Host.Buy( 7, 1, w.Rev( 7 ), w.Now, "water", 1, 10, true );
		Check( w.Game.Banks[7] == 1000 && w.Host.Find( 7 ).Message.StartsWith( "Le prix a changé" ), "ancien prix refusé" );
		var again = new UixHost( w.Game );
		Check( again.AdminView( 7, true ).Items.First( x => x.Id == "water" ).Price == 25, "gardé après redémarrage" );
	} );
	public static void T67_vendeurs_places_deplaces_retires() => InScene( () =>
	{
		var w = Start( 7 );
		Check( !w.Host.AdminPlaceSeller( 7, false, "" ).Allowed && w.Game.Sellers.Count == 0, "refusé sans permission" );
		w.Game.NoSpot = true; w.Host.AdminPlaceSeller( 7, true, "" ); w.Game.NoSpot = false;
		Check( w.Game.Sellers.Count == 0, "pas de place" );
		w.Host.AdminPlaceSeller( 7, true, "" );
		var view = w.Host.AdminPlaceSeller( 7, true, "" );
		Check( view.Sellers.Count == 2 && w.Game.Sellers.Count == 2, "deux vendeurs" );
		w.Advance();
		Check( w.Game.Sellers.Count == 2, "pas recréés à chaque passage" );
		var first = w.Game.Sellers[0];
		view = w.Host.AdminPlaceSeller( 7, true, first.Name );
		// Le moteur ne détruit qu'en fin d'image.
		Check( view.Sellers.Count == 2 && !Alive( first ) && w.Game.Sellers.Count == 3, "déplacé" );
		view = w.Host.AdminRemoveSeller( 7, true, view.Sellers[0].Id );
		Check( view.Sellers.Count == 1 && w.Game.Sellers.Count( x => Alive( x ) ) == 1, "retiré" );
		w.Game.Sellers.First( x => x.IsValid() ).Destroy(); Game.ActiveScene.ProcessDeletes(); w.Advance();
		Check( w.Game.Sellers.Count( x => Alive( x ) ) == 1, "recréé s'il disparaît" );
		w.Game.Map = "carte_b"; w.Advance();
		Check( w.Game.Sellers.Count( x => Alive( x ) ) == 0, "absent d'une autre carte" );
		w.Game.Map = "carte_a"; w.Host = new UixHost( w.Game ); w.Advance();
		Check( w.Game.Sellers.Count( x => Alive( x ) ) == 1, "revient après redémarrage" );
	} );
	public static void T68_boutique_illisible_ou_argent_gele() => InScene( () =>
	{
		var w = Start( 7 );
		FileSystem.Data.WriteAllText( UixStore.Root + "/shop.json", "{cassé" );
		w.Host = new UixHost( w.Game ); w.Advance();
		w.Host.AdminPlaceSeller( 7, true, "" ); w.Host.AdminSetPrice( 7, true, "water", 5 );
		Check( w.Game.Sellers.Count == 0 && FileSystem.Data.ReadAllText( UixStore.Root + "/shop.json" ) == "{cassé", "fichier laissé intact" );
		FileSystem.Data.DeleteFile( UixStore.Root + "/shop.json" );
		w = Shop( 7 ); w.Game.Banks[7] = 100; w.Game.Open = false;
		Check( Buy( w, 7, "water", 1, true ) == "Le vendeur est fermé pour le moment." && CountOf( w, 7, "water" ) == 0, "rien de gratuit" );
	} );
	public static void T69_mort_et_double_achat() => InScene( () =>
	{
		var w = Shop( 7 );
		w.Game.Banks[7] = 100;
		string second = null;
		w.Game.During = () => { w.Game.During = null; w.Now += 1; _ = w.Host.Buy( 7, 2, w.Rev( 7 ), w.Now, "water", 1, 10, true ); second = w.Host.Find( 7 ).Message; };
		Buy( w, 7, "water", 1, true );
		Check( second == "Un paiement est déjà en cours." && w.Game.Banks[7] == 90 && CountOf( w, 7, "water" ) == 1, "un seul paiement" );
		w.Die( 7 );
		Check( w.Host.View( 7 ).Shop == null, "étal fermé à la mort" );
	} );

	// --- DXRP ne répond pas tout de suite : avec une clé serveur, chaque paiement attend son API. Le banc fournit la scène.

	static UixWorld SlowShop( long id )
	{
		var w = Shop( id );
		w.Game.Banks[id] = 100; w.Game.Wallets[id] = 100;
		w.Game.Slow = 0.05f;
		return w;
	}
	static void Fill( UixWorld w, long id ) { for ( int a = 0; a < 3; a++ ) for ( int i = 0; i < w.Host.Find( id ).Slots( a ).Length; i++ ) w.Put( id, a, i, "keys", 1 ); }
	/// <summary>Achète 2 eaux (20 $) en vérifiant que la réponse attend DXRP et qu'un second achat est refusé d'ici là.</summary>
	static async Task SlowBuy( UixWorld w, long id, bool card )
	{
		w.Now += 1;
		var inventory = w.Host.Find( id );
		int request = inventory.Ack + 1;
		Task buy = w.Host.Buy( id, request, w.Rev( id ), w.Now, "water", 2, 10, card );
		Check( inventory.Ack != request && Buy( w, id, "water", 1, card ) == "Un paiement est déjà en cours.", "un seul paiement pendant l'attente" );
		for ( int i = 0; i < 200 && !buy.IsCompleted; i++ ) await UixFakeGame.Pause( 0.01f );
		if ( !buy.IsCompletedSuccessfully )
		{
			// Laisse DXRP finir, pour dire ce que le joueur a perdu.
			await UixFakeGame.Pause( 0.1f );
			Check( false, $"achat interrompu, {w.Game.Banks[id]} $ en banque, {w.Game.Wallets[id]} $ en liquide, {inventory.Everything().Count( x => x.Id == "water" )} pile d'eau : {(buy.Exception == null ? "jamais fini" : buy.Exception.InnerException.Message)}" );
		}
		Check( inventory.Ack == request, "le joueur reçoit la réponse" );
	}
	/// <summary>Le joueur peut de nouveau acheter.</summary>
	static async Task Free( UixWorld w, long id )
	{
		long bank = w.Game.Banks[id];
		int water = CountOf( w, id, "water" );
		await SlowBuy( w, id, true );
		Check( w.Host.Find( id ).Message == "Acheté : 2 x Eau" && w.Game.Banks[id] == bank - 20 && CountOf( w, id, "water" ) == water + 2, "le joueur n'est pas bloqué : " + w.Host.Find( id ).Message );
	}
	public static async Task T95_attente_achat_reussi()
	{
		var w = SlowShop( 7 );
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ).Message == "Acheté : 2 x Eau" && w.Game.Banks[7] == 80 && CountOf( w, 7, "water" ) == 2, "banque : " + w.Host.Find( 7 ).Message );
		w.Put( 7, P, 5, "cash", 15 );
		await SlowBuy( w, 7, false );
		Check( CountOf( w, 7, "cash" ) == 0 && w.Game.Wallets[7] == 95 && w.Game.Banks[7] == 80 && CountOf( w, 7, "water" ) == 4, "liquide : " + w.Host.Find( 7 ).Message );
		await Free( w, 7 );
	}
	public static async Task T96_attente_refus_et_remboursement()
	{
		var w = SlowShop( 7 );
		w.Game.RefuseCharge = true;
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ).Message == "Paiement refusé." && w.Game.Banks[7] == 100 && CountOf( w, 7, "water" ) == 0, "refus de DXRP" );
		w.Game.RefuseCharge = false;
		await Free( w, 7 );
		// L'inventaire se remplit pendant que le paiement est traité.
		w = SlowShop( 7 );
		w.Game.During = () => Fill( w, 7 );
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ).Message == "Inventaire plein." && w.Game.Banks[7] == 100 && w.Game.Refunded == 20 && CountOf( w, 7, "water" ) == 0, "remboursé : " + w.Host.Find( 7 ).Message );
		w.Game.During = null;
		w.Host.Find( 7 ).Slots( P )[0] = null;
		await Free( w, 7 );
		// Le joueur part pendant le paiement.
		w = SlowShop( 7 );
		w.Game.During = () => { w.Game.All.Remove( 7 ); w.Host.Close( 7 ); };
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ) == null && w.Game.Banks[7] == 100 && w.Game.Refunded == 20, "remboursé après son départ" );
	}
	public static async Task T97_attente_puis_panne()
	{
		var w = SlowShop( 7 );
		w.Game.CrashCharge = true;
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ).Message == "Paiement refusé." && CountOf( w, 7, "water" ) == 0 && w.Game.Refunded == 0, "panne au paiement : " + w.Host.Find( 7 ).Message );
		w.Game.CrashCharge = false;
		await Free( w, 7 );
		w = SlowShop( 7 );
		w.Game.CrashCredit = true;
		w.Game.During = () => Fill( w, 7 );
		await SlowBuy( w, 7, true );
		Check( w.Host.Find( 7 ).Message.StartsWith( "Achat annulé. Remboursement non confirmé" ) && CountOf( w, 7, "water" ) == 0, "panne au remboursement : " + w.Host.Find( 7 ).Message );
		w.Game.CrashCredit = false; w.Game.During = null;
		w.Host.Find( 7 ).Slots( P )[0] = null;
		await Free( w, 7 );
	}

	// --- Coffres.

	static UixWorld Chest( long id, int access, string job )
	{
		var w = Start( id );
		w.Game.Join( 8 ); w.Advance();
		var view = w.Host.AdminPlaceChest( id, true, "" );
		w.Host.AdminSetChest( id, true, view.Chests[0].Id, access, job );
		return w;
	}
	static UixWorld Restart( UixWorld w )
	{
		w.Host = new UixHost( w.Game );
		w.Advance();
		return w;
	}
	static bool OpenChest( UixWorld w, long id )
	{
		w.Now += 1;
		w.Host.OpenChest( id, w.Game.Chests[w.Game.Chests.Count - 1], w.Now );
		return w.Host.View( id ).GroundIsChest;
	}
	static int InChest( UixWorld w, long id, string item ) => w.Host.Find( id ).Bag.Slots.Where( x => x != null && x.Id == item ).Sum( x => x.Count );

	public static void T70_coffre_personnel() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Personal, "" );
		w.Put( 7, P, 0, "water", 5 );
		Check( OpenChest( w, 7 ) && w.Host.View( 7 ).Ground.Length == 24 && w.Host.View( 7 ).GroundMaxWeight == 50000 && w.Host.View( 7 ).GroundLabel == "Coffre personnel", "24 places, 50 kg" );
		w.Move( 7, P, 0, G, 23, 3 );
		Check( CountOf( w, 7, "water" ) == 2 && InChest( w, 7, "water" ) == 3, "déposé" );
		Check( OpenChest( w, 8 ) && InChest( w, 8, "water" ) == 0, "chacun son contenu" );
		w.TakeBag( 7 );
		Check( w.Host.View( 7 ).GroundIsChest && InChest( w, 7, "water" ) == 3, "un coffre ne se prend pas" );
		Restart( w );
		Check( OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 3 && CountOf( w, 7, "water" ) == 2, "gardé après redémarrage" );
		w.Use( 7, G, 23 );
		Check( CountOf( w, 7, "water" ) == 5 && InChest( w, 7, "water" ) == 0, "repris" );
	} );
	public static void T71_coffre_public_partage() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		w.Put( 7, P, 0, "water", 5 );
		OpenChest( w, 7 ); OpenChest( w, 8 );
		int seen = w.Rev( 8 );
		w.Move( 7, P, 0, G, 0, 5 );
		Check( InChest( w, 8, "water" ) == 5 && w.Rev( 8 ) > seen, "l'autre voit le changement" );
		w.Now += 1; w.Host.Use( 8, 1, seen, w.Now, G, 0 );
		Check( CountOf( w, 8, "water" ) == 0, "vue périmée refusée" );
		w.Use( 8, G, 0 ); w.Use( 7, G, 0 );
		Check( CountOf( w, 8, "water" ) == 5 && CountOf( w, 7, "water" ) == 0, "un seul l'obtient" );
		Restart( w );
		Check( CountOf( w, 8, "water" ) == 5 && OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 0, "rien en double au redémarrage" );
	} );
	public static void T72_coffre_de_metier() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Jobs, "police" );
		Check( !OpenChest( w, 7 ), "sans métier" );
		w.Game.Work[7] = "medic"; Check( !OpenChest( w, 7 ), "autre métier" );
		w.Game.Work[7] = "police"; Check( OpenChest( w, 7 ) && w.Host.View( 7 ).GroundLabel == "Coffre Policier", "policier" );
		w.Game.Work[7] = "medic"; w.Put( 7, P, 0, "water", 1 ); w.Move( 7, P, 0, G, 0, 1 );
		Check( CountOf( w, 7, "water" ) == 1 && w.Host.View( 7 ).Ground == null, "fermé au changement de métier" );
		var id = w.Host.Chests.Here()[0].Id;
		w.Host.AdminSetChest( 7, true, id, UixChestSpot.Jobs, "medic" ); Check( OpenChest( w, 7 ), "deux métiers" );
		w.Host.AdminSetChest( 7, true, id, UixChestSpot.Jobs, "medic" ); Check( w.Host.View( 7 ).Ground == null && !OpenChest( w, 7 ), "métier retiré, coffre refermé" );
		w.Host.AdminSetChest( 7, true, id, UixChestSpot.Jobs, "inconnu" ); w.Host.AdminSetChest( 7, true, id, 9, "" ); w.Host.AdminSetChest( 7, false, id, 1, "" );
		Check( w.Host.Chests.Here()[0].JobIds.Count == 1 && w.Host.Chests.Here()[0].Access == 2, "réglages refusés" );
	} );
	public static void T73_distance_et_limites() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Personal, "" );
		OpenChest( w, 7 );
		for ( int i = 0; i < 9; i++ ) w.Host.Find( 7 ).Bag.Slots[i] = new UixStack { Id = "water", Label = "Eau", Count = 10 };
		w.Put( 7, P, 0, "water", 10 ); w.Move( 7, P, 0, G, 12, 10 );
		Check( InChest( w, 7, "water" ) == 100, "50 kg" );
		w.Put( 7, P, 1, "water", 1 ); w.Move( 7, P, 1, G, 13, 1 );
		Check( CountOf( w, 7, "water" ) == 1 && w.Host.Find( 7 ).Message == "Poids maximal atteint.", "pas au-delà" );
		w.Game.Far.Add( 7 ); w.Move( 7, G, 0, P, 3, 1 );
		Check( CountOf( w, 7, "water" ) == 1 && w.Host.View( 7 ).Ground == null && !OpenChest( w, 7 ), "trop loin" );
	} );
	public static void T74_deplacer_et_retirer_garde_le_contenu() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		w.Put( 7, P, 0, "water", 4 ); OpenChest( w, 7 ); w.Move( 7, P, 0, G, 0, 4 );
		var id = w.Host.Chests.Here()[0].Id;
		w.Host.AdminPlaceChest( 7, true, id );
		Check( w.Host.View( 7 ).Ground == null && OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 4, "déplacé" );
		var view = w.Host.AdminRemoveChest( 7, true, id );
		Check( view.Chests.Count == 1 && view.Chests[0].Removed && !OpenChest( w, 7 ), "retiré" );
		Restart( w ); Check( !OpenChest( w, 7 ), "toujours retiré" );
		w.Host.AdminPlaceChest( 7, true, id );
		Check( OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 4, "remis, contenu intact" );
		w.Host.AdminSetChest( 7, true, id, 0, "" ); Check( OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 0, "personnel : à part" );
		w.Host.AdminSetChest( 7, true, id, 1, "" ); Check( OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 4, "public : retrouvé" );
	} );
	public static void T75_coupure_pendant_un_echange() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		w.Put( 7, P, 0, "water", 5 ); OpenChest( w, 7 ); w.Move( 7, P, 0, G, 0, 1 );
		var key = w.Host.Find( 7 ).Bag.Key;
		var folder = UixStore.Root + "/";
		Check( !FileSystem.Data.FileExists( folder + "pending.json" ), "journal effacé après l'échange" );
		FileSystem.Data.WriteAllText( folder + "pending.json", "{\"SteamId\":7,\"Key\":\"" + key + "\",\"Save\":\"{}\",\"Chest\":\"{}\",\"Checksum\":1}" );
		Restart( w );
		Check( CountOf( w, 7, "water" ) == 4 && OpenChest( w, 7 ) && InChest( w, 7, "water" ) == 1, "journal abîmé ignoré" );
		Check( !FileSystem.Data.FileExists( folder + "pending.json" ) && FileSystem.Data.FindFile( folder, "pending.json.*.corrupt", false ).Any(), "mis de côté" );
	} );
	static ulong Sum( string value )
	{
		ulong hash = 14695981039346656037UL;
		foreach ( char c in value ) hash = unchecked( (hash ^ c) * 1099511628211UL );
		return hash;
	}
	static Dictionary<string, string> Files( string path )
	{
		var files = new Dictionary<string, string>();
		foreach ( var end in new[] { ".0", ".1" } ) files[path + end] = FileSystem.Data.FileExists( path + end ) ? FileSystem.Data.ReadAllText( path + end ) : null;
		return files;
	}
	static void PutBack( Dictionary<string, string> files )
	{
		foreach ( var file in files )
			if ( file.Value != null ) FileSystem.Data.WriteAllText( file.Key, file.Value );
			else if ( FileSystem.Data.FileExists( file.Key ) ) FileSystem.Data.DeleteFile( file.Key );
	}
	/// <summary>Coupure après l'écriture du journal : aucun des deux écrit, le joueur seul, ou les deux sans que le journal soit effacé.</summary>
	public static void T79_journal_rejoue_apres_une_coupure() => InScene( () =>
	{
		for ( int cut = 0; cut < 3; cut++ )
		{
			var w = Chest( 7, UixChestSpot.Public, "" );
			w.Put( 7, P, 0, "water", 5 ); OpenChest( w, 7 ); w.Move( 7, P, 0, G, 0, 1 );
			var key = w.Host.Find( 7 ).Bag.Key;
			var player = Files( UixStore.PathFor( 7 ) );
			var chest = Files( UixStore.Root + "/chests/" + key + ".json" );
			w.Move( 7, P, 0, G, 0, 3 );
			var pending = new UixPending { SteamId = 7, Key = key, Save = Json.Serialize( w.Save( 7 ) ), Chest = Json.Serialize( new UixChestSave { Slots = w.Host.Find( 7 ).Bag.Slots } ) };
			pending.Checksum = Sum( pending.SteamId + "|" + pending.Key + "|" + pending.Save + "|" + pending.Chest );
			if ( cut < 1 ) PutBack( player );
			if ( cut < 2 ) PutBack( chest );
			FileSystem.Data.WriteAllText( UixStore.Root + "/pending.json", Json.Serialize( pending ) );
			Restart( w );
			Check( OpenChest( w, 7 ) && CountOf( w, 7, "water" ) == 1 && InChest( w, 7, "water" ) == 4, "coupure " + cut + " : échange terminé" );
			Check( !FileSystem.Data.FileExists( UixStore.Root + "/pending.json" ), "journal effacé" );
		}
	} );
	public static void T82_sacs_portes_publies() => InScene( () =>
	{
		var w = Start( 7 );
		Check( w.Host.WornPacks() == "7:basic", "sac de départ : " + w.Host.WornPacks() );
		w.Put( 7, P, 0, "backpack_premium", 1 ); w.Use( 7, P, 0 );
		w.Game.Join( 8 ); w.Advance();
		Check( w.Host.WornPacks() == "7:premium;8:basic", "deux joueurs : " + w.Host.WornPacks() );
		w.Die( 7 );
		Check( w.Host.WornPacks() == "8:basic", "tombé à la mort : " + w.Host.WornPacks() );
		w.Game.All.Remove( 8 ); w.Host.Close( 8 );
		Check( w.Host.WornPacks() == "", "joueur parti" );
	} );
	public static void T83_sacs_portes_illisibles_ignores()
	{
		var tiers = UixWornPacks.Parse( "7:premium;;x:basic;8;9:inconnu;10:basic:1;11:improved" );
		Check( tiers.Count == 2 && tiers[7] == "premium" && tiers[11] == "improved", "seuls les bons" );
		Check( UixWornPacks.Parse( null ).Count == 0 && UixWornPacks.Parse( "" ).Count == 0, "vide" );
	}
	public static void T84_jeter_le_sac_porte() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Put( 7, B, 2, "water", 4 ); w.Put( 7, P, 0, "bread", 1 );
		w.Game.All[7].NoRoom = true;
		Check( w.DropPack( 7 ).Contains( "Aucune place" ) && CountOf( w, 7, "water" ) == 4 && w.Host.WornPacks().StartsWith( "7:" ), "sans place, il reste sur le dos" );
		w.Game.All[7].NoRoom = false;
		Check( w.DropPack( 7 ) == "Sac de base jeté" && w.Save( 7 ).Pack == null && CountOf( w, 7, "bread" ) == 1, "jeté, poches gardées" );
		var bag = w.Game.Bags.Last();
		Check( bag.Place.Yaw == 90 && bag.Slots[2].Count == 4 && w.Host.WornPacks() == "8:basic", "contenu au sol, plus rien sur le dos" );
		Check( w.DropPack( 7 ).Contains( "ne portes pas" ) && w.Game.Bags.Count == 1, "une seule fois" );
		RestartBags( w );
		bag = w.Game.Bags.Single();
		Check( w.Save( 7 ).Pack == null && CountOf( w, 7, "water" ) == 0, "rien en double après relance" );
		w.Now += 1; w.Host.OpenBag( 7, bag, w.Now );
		Check( w.TakeBag( 7 ) == "Sac de base ramassé" && CountOf( w, 7, "water" ) == 4 && w.Host.WornPacks().StartsWith( "7:basic" ), "repris avec son contenu" );
	} );
	// Le monde disparaît avec le serveur : seules les sauvegardes restent.
	static void RestartBags( UixWorld w )
	{
		w.Game.Bags.Clear(); w.Game.Items.Clear();
		Restart( w );
	}
	static UixBag Thrown( UixWorld w, int water )
	{
		w.Put( 7, B, 0, "water", water );
		w.DropPack( 7 );
		return w.Game.Bags.Last();
	}
	public static void T85_sac_au_sol_garde_au_redemarrage() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		Thrown( w, 4 );
		w.Die( 8 ); w.Respawn( 8 );
		RestartBags( w );
		Check( w.Game.Bags.Count == 2 && w.Game.Bags.Count( x => x.Place.X == 7 && x.Place.Yaw == 90 && x.Owner == 7 && x.Slots[0]?.Count == 4 ) == 1, "jeté et tombé à la mort, à leur place" );
		var bag = w.Game.Bags.First( x => x.Owner == 7 );
		w.Open( 8, bag ); w.Move( 8, G, 0, P, 0, 1 );
		RestartBags( w );
		bag = w.Game.Bags.First( x => x.Owner == 7 );
		Check( bag.Slots[0].Count == 3 && CountOf( w, 8, "water" ) == 1, "fouille gardée des deux côtés" );
		w.Open( 8, bag ); w.TakeBag( 8 );
		RestartBags( w );
		Check( w.Game.Bags.Count == 1 && CountOf( w, 8, "water" ) == 4, "pris : il ne revient pas" );
		Check( !FileSystem.Data.FindFile( UixStore.Root + "/chests", bag.Key + "*", false ).Any(), "sauvegarde effacée" );
	} );
	public static void T86_sac_au_sol_dix_minutes_de_serveur_allume() => InScene( () =>
	{
		var w = Start( 7 );
		var bag = Thrown( w, 4 );
		w.Advance(); w.Now += 500; w.Host.Tick( w.Now );
		Check( !bag.Gone, "encore là" );
		RestartBags( w ); bag = w.Game.Bags.Single();
		w.Now += 550; w.Host.Tick( w.Now );
		Check( !bag.Gone, "le délai repart après un redémarrage" );
		w.Open( 7, bag ); Check( w.Host.View( 7 ).Ground != null, "ouvert" );
		w.Now += 100; w.Host.Tick( w.Now );
		Check( bag.Gone && w.Host.View( 7 ).Ground == null, "temps écoulé" );
		RestartBags( w ); Check( w.Game.Bags.Count == 0, "ne revient pas" );
	} );
	public static void T87_sac_au_sol_recree_et_autre_carte() => InScene( () =>
	{
		var w = Start( 7 );
		var bag = Thrown( w, 4 );
		w.Game.Bags.Clear(); w.Advance(); w.Advance();
		Check( w.Game.Bags.Count == 1 && w.Game.Bags[0] == bag, "objet effacé du monde : recréé" );
		var map = w.Game.Map;
		w.Game.Map = "ailleurs"; RestartBags( w );
		Check( w.Game.Bags.Count == 0, "pas sur une autre carte" );
		w.Now += 5000; w.Host.Tick( w.Now );
		w.Game.Map = map; RestartBags( w );
		Check( w.Game.Bags.Count == 1 && w.Game.Bags[0].Slots[0].Count == 4, "toujours là au retour" );
	} );
	public static void T88_sac_au_sol_coupures_et_fichier_abime() => InScene( () =>
	{
		// Coupure juste après l'écriture du sac pris, avant l'effacement de son fichier.
		var w = Start( 7 );
		var bag = Thrown( w, 4 );
		var path = UixStore.Root + "/chests/" + bag.Key + ".json";
		w.Open( 7, bag );
		var files = Files( path );
		w.TakeBag( 7 );
		PutBack( files );
		bag.Gone = true;
		Check( UixStore.WriteTransfer( 7, w.Save( 7 ), bag.Key, bag.ToSave() ), "écrit comme pris" );
		RestartBags( w );
		Check( w.Game.Bags.Count == 0 && CountOf( w, 7, "water" ) == 4 && !FileSystem.Data.FileExists( path + ".0" ) && !FileSystem.Data.FileExists( path + ".1" ), "pas de double, fichiers effacés" );
		// Coupure pendant le jet : seul le journal est écrit.
		var player = Files( UixStore.PathFor( 7 ) );
		w.DropPack( 7 ); bag = w.Game.Bags.Last();
		path = UixStore.Root + "/chests/" + bag.Key + ".json";
		var pending = new UixPending { SteamId = 7, Key = bag.Key, Save = Json.Serialize( w.Save( 7 ) ), Chest = Json.Serialize( bag.ToSave() ) };
		pending.Checksum = Sum( pending.SteamId + "|" + pending.Key + "|" + pending.Save + "|" + pending.Chest );
		PutBack( player ); UixStore.DeleteChest( bag.Key );
		FileSystem.Data.WriteAllText( UixStore.Root + "/pending.json", Json.Serialize( pending ) );
		RestartBags( w );
		Check( w.Save( 7 ).Pack == null && w.Game.Bags.Count == 1 && w.Game.Bags[0].Slots[0].Count == 4, "jet terminé au redémarrage" );
		// Fichier abîmé : ignoré, jamais effacé.
		foreach ( var end in new[] { ".0", ".1" } ) if ( FileSystem.Data.FileExists( path + end ) ) FileSystem.Data.WriteAllText( path + end, "cassé" );
		RestartBags( w );
		Check( w.Game.Bags.Count == 0 && (FileSystem.Data.FileExists( path + ".0" ) || FileSystem.Data.FileExists( path + ".1" )), "laissé intact" );
	} );
	public static void T89_arme_dans_un_sac_au_sol_et_instantane_DXRP() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Game.Give( 7, "ak", 17 ); w.Store( 7 ); w.Move( 7, H, 0, B, 1, 1 ); w.DropPack( 7 );
		w.Game.Give( 7, "ak", 17 ); RestartBags( w );
		Check( w.Game.All[7].Weapons.Count == 0 && w.Game.Bags.Single().Slots[1].Id == "ak", "doublon rendu par DXRP retiré" );
		w.Die( 8 ); w.Respawn( 8 );
		w.Open( 8, w.Game.Bags.First( x => x.Owner == 7 ) ); w.TakeBag( 8 );
		w.Game.Give( 8, "ak", 3 ); RestartBags( w );
		Check( w.Game.All[8].Weapons.Count == 1, "l'arme DXRP d'un autre joueur n'est pas touchée" );
	} );
	public static void T90_sacs_et_redemarrages_au_hasard_sans_perte() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		var random = new Random( 3 );
		w.Put( 7, B, 0, "water", 9 ); w.Put( 8, B, 2, "water", 6 );
		w.Host.SaveAll();
		for ( int step = 0; step < 250; step++ )
		{
			w.Host.Bags.Settings.BagMinutes = w.Host.Bags.Settings.ItemMinutes = 1000000;
			long id = random.Next( 7, 9 );
			w.Game.All[id].NoRoom = random.Next( 0, 5 ) == 0;
			int action = random.Next( 0, 10 );
			if ( action < 4 ) w.Move( id, random.Next( 1, 4 ), random.Next( 0, 6 ), random.Next( 1, 4 ), random.Next( 0, 6 ), random.Next( 1, 5 ) );
			else if ( action == 4 ) w.DropPack( id );
			else if ( action == 5 ) { w.Die( id ); w.Respawn( id ); }
			else if ( action == 6 ) w.TakeBag( id );
			else if ( action < 9 ) { if ( w.Game.Bags.Count > 0 ) w.Open( id, w.Game.Bags[random.Next( 0, w.Game.Bags.Count )] ); }
			else RestartBags( w );
			w.Game.Bags.RemoveAll( x => x.Gone );
			int water = CountOf( w, 7, "water" ) + CountOf( w, 8, "water" ) + w.Game.Bags.SelectMany( x => x.Slots ).Where( x => x != null ).Sum( x => x.Count );
			int packs = w.Game.Bags.Count + (w.Save( 7 ).Pack == null ? 0 : 1) + (w.Save( 8 ).Pack == null ? 0 : 1);
			Check( water == 15 && packs == 2, "étape " + step + " : eau " + water + ", sacs " + packs );
		}
	} );
	public static void T91_un_joueur_non_ecrit_ne_bloque_pas_les_autres() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Put( 7, B, 0, "water", 4 ); w.Put( 8, B, 0, "water", 2 );
		FileSystem.Data.DeleteFile( UixStore.PathFor( 7 ) + ".0" ); FileSystem.Data.DeleteFile( UixStore.PathFor( 7 ) + ".1" );
		FileSystem.Data.CreateDirectory( UixStore.PathFor( 7 ) + ".1" );
		w.DropPack( 7 );
		Check( w.Game.Bags.Count == 0 && CountOf( w, 7, "water" ) == 4 && !FileSystem.Data.FileExists( UixStore.Root + "/pending.json" ), "annulé, sac gardé" );
		Check( w.DropPack( 8 ) == "Sac de base jeté" && w.Game.Bags.Count == 1, "l'autre joueur n'est pas bloqué" );
	} );
	public static void T92_objet_et_arme_au_sol_gardes_au_redemarrage() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		w.Put( 7, P, 0, "water", 4 );
		w.Drop( 7, P, 0 );
		w.Game.Give( 7, "ak", 17 ); w.Store( 7 ); w.Press( 7, 1 ); w.Game.Dice = 0; w.Die( 7 ); w.Respawn( 7 );
		Check( w.Game.Ground.Count == 2, "jeté, et arme tombée à la mort" );
		w.Game.Give( 7, "ak", 17 );
		RestartBags( w );
		Check( w.Game.Ground.Count == 2 && w.Game.Items.All( x => x.Place.X == 7 ) && w.Game.Ground.Any( x => x.Id == "ak" && x.Data == "17" ), "revenus à leur place, munitions comprises" );
		Check( w.Game.All[7].Weapons.Count == 0 && w.Total( 7, "ak" ) == 1, "doublon rendu par DXRP retiré" );
		w.Advance(); Check( w.Take( 8 ), "premier" ); w.Advance(); Check( w.Take( 8 ), "deuxième" );
		RestartBags( w );
		Check( w.Game.Ground.Count == 0 && CountOf( w, 8, "water" ) == 4 && w.Total( 8, "ak" ) == 1, "ramassés : ils ne reviennent pas" );
	} );
	public static void T93_reglages_du_sol_dans_F7() => InScene( () =>
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "water", 4 ); w.Drop( 7, P, 0 ); Thrown( w, 2 );
		var view = w.Host.AdminView( 7, true );
		Check( view.GroundBags == 1 && view.GroundItems == 1 && view.Ground.BagMinutes == 10 && view.Ground.ItemMinutes == 5 && view.Ground.KeepBags && view.Ground.KeepItems, "réglages de départ" );
		Check( !w.Host.AdminSetGround( 7, false, true, 1, false ).Allowed && w.Host.Bags.Settings.KeepItems, "refusé sans permission" );
		foreach ( var wrong in new[] { 0, -5, 1441 } ) Check( w.Host.AdminSetGround( 7, true, true, wrong, true ).Notice.StartsWith( "Durée refusée" ), "durée " + wrong );
		w.Host.AdminSetGround( 7, true, true, 20, true );
		w.Advance(); w.Now += 900; w.Host.Tick( w.Now );
		Check( w.Game.Bags[0].Gone && !w.Game.Items[0].Gone, "sac parti après 10 min, objet réglé sur 20" );
		w.Host.AdminSetGround( 7, true, true, 1, true ); w.Host.Tick( w.Now );
		Check( w.Game.Items[0].Gone, "durée raccourcie : vaut aussi pour lui" );
		w.Host.AdminSetGround( 7, true, true, 30, false );
		w.Put( 7, P, 0, "water", 4 ); w.Drop( 7, P, 0 ); w.Save( 7 ).Pack = new UixStack[6]; w.Save( 7 ).PackTier = "basic"; Thrown( w, 2 );
		RestartBags( w );
		Check( w.Game.Items.Count == 0 && w.Game.Bags.Count == 1, "objets perdus, sacs gardés" );
		view = w.Host.AdminView( 7, true );
		Check( view.Ground.ItemMinutes == 30 && !view.Ground.KeepItems && view.Ground.BagMinutes == 10, "réglages relus" );
		w.Host.AdminSetGround( 7, true, true, 30, true ); RestartBags( w );
		Check( w.Game.Items.Count == 0, "effacés pour de bon" );
		foreach ( var end in new[] { ".0", ".1" } ) FileSystem.Data.WriteAllText( UixStore.Root + "/ground.json" + end, "cassé" );
		RestartBags( w );
		Check( w.Host.Bags.Settings.ItemMinutes == 5 && w.Game.Bags.Count == 1 && w.Host.AdminSetGround( 7, true, false, 3, true ).Notice == "Réglage non enregistré."
			&& FileSystem.Data.ReadAllText( UixStore.Root + "/ground.json.0" ) == "cassé", "fichier abîmé : départ, laissé intact" );
	} );
	public static void T94_objets_et_redemarrages_au_hasard_sans_perte() => InScene( () =>
	{
		var w = Start( 7 );
		w.Game.Join( 8 ); w.Advance();
		var random = new Random( 5 );
		w.Put( 7, B, 0, "water", 9 ); w.Put( 8, P, 2, "water", 6 );
		w.Host.SaveAll();
		for ( int step = 0; step < 250; step++ )
		{
			w.Host.Bags.Settings.BagMinutes = w.Host.Bags.Settings.ItemMinutes = 1000000;
			long id = random.Next( 7, 9 );
			w.Game.All[id].NoRoom = random.Next( 0, 5 ) == 0;
			int action = random.Next( 0, 10 );
			if ( action < 3 ) w.Move( id, random.Next( 1, 4 ), random.Next( 0, 6 ), random.Next( 1, 4 ), random.Next( 0, 6 ), random.Next( 1, 5 ) );
			else if ( action < 6 ) w.Drop( id, random.Next( 1, 3 ), random.Next( 0, 6 ) );
			else if ( action < 8 ) { w.Now += 1; if ( w.Game.Items.Count > 0 ) w.Take( id ); }
			else if ( action == 8 ) { w.Die( id ); w.Respawn( id ); if ( w.Game.Bags.Count > 0 ) { w.Open( id, w.Game.Bags[0] ); w.TakeBag( id ); } }
			else RestartBags( w );
			w.Game.Bags.RemoveAll( x => x.Gone );
			int water = CountOf( w, 7, "water" ) + CountOf( w, 8, "water" ) + w.Game.Ground.Sum( x => x.Count ) + w.Game.Bags.SelectMany( x => x.Slots ).Where( x => x != null ).Sum( x => x.Count );
			Check( water == 15, "étape " + step + " : eau " + water );
		}
	} );
	public static void T80_noms_traduits_chez_le_joueur() => InScene( () =>
	{
		Func<string, string> find = x => x == "#a.b" ? "L'\"arme\" \\ de\nservice" : x == "#job.name" ? "Citoyen" : x;
		// Sans traduction connue, le texte doit rester tel quel, et le JSON lisible.
		foreach ( var text in new[] { null, "", "Eau", "#", "a # b", "#ff8800", "Coffre #roleplay.job.inconnu.name, #x.y. Fin", "fin#" } )
			Check( UixText.Translate( text, false, find ) == text, "inchangé : " + text );
		var view = new UixView { Message = "#a.b rangé. \"#job.name\".", GroundLabel = "#c.d" };
		var back = Json.Deserialize<UixView>( UixText.Translate( Json.Serialize( view ), true, find ) );
		Check( back.Message == "L'\"arme\" \\ de service rangé. \"Citoyen\"." && back.GroundLabel == "#c.d", "JSON : " + back.Message );
	} );
	public static void T81_noms_de_metier_traduits() => Check( UixText.Translate( "Coffre #job.name, #job.name.", false, x => x == "#job.name" ? "Citoyen" : x ) == "Coffre Citoyen, Citoyen.", "phrase" );
	public static void T76_coffre_ou_liste_illisible() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		w.Put( 7, P, 0, "water", 5 ); OpenChest( w, 7 ); w.Move( 7, P, 0, G, 0, 5 );
		var path = UixStore.Root + "/chests/" + w.Host.Find( 7 ).Bag.Key + ".json";
		foreach ( var end in new[] { ".0", ".1" } ) if ( FileSystem.Data.FileExists( path + end ) ) FileSystem.Data.WriteAllText( path + end, "cassé" );
		Restart( w );
		Check( !OpenChest( w, 7 ), "coffre illisible refusé" );
		FileSystem.Data.WriteAllText( UixStore.Root + "/chests.json", "{cassé" );
		Restart( w ); w.Host.AdminPlaceChest( 7, true, "" );
		Check( w.Host.Chests.Here().Count == 0 && FileSystem.Data.ReadAllText( UixStore.Root + "/chests.json" ) == "{cassé", "liste laissée intacte" );
	} );
	public static void T77_arme_au_coffre_et_instantane_DXRP() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		w.Game.Give( 7, "ak", 17 ); w.Store( 7 ); w.Press( 7, 1 );
		OpenChest( w, 7 ); w.Move( 7, H, 0, G, 0, 1 );
		Check( w.Game.All[7].Weapons.Count == 0 && InChest( w, 7, "ak" ) == 1, "arme sortie rangée au coffre" );
		// Redémarrage brutal : DXRP rend l'arme de son dernier instantané.
		w.Game.Give( 7, "ak", 17 ); Restart( w );
		Check( w.Game.All[7].Weapons.Count == 0 && OpenChest( w, 7 ) && InChest( w, 7, "ak" ) == 1, "doublon retiré" );
		OpenChest( w, 8 ); w.Use( 8, G, 0 );
		Check( w.Save( 8 ).Hands[0].Id == "ak" && w.Save( 8 ).Hands[0].StoredUtc == 0, "prise par l'autre" );
		w.Game.Give( 8, "ak", 3 ); Restart( w );
		Check( w.Game.All[8].Weapons.Count == 1, "sa propre arme DXRP n'est pas retirée" );
	} );
	public static void T78_coffres_au_hasard_sans_perte() => InScene( () =>
	{
		var w = Chest( 7, UixChestSpot.Public, "" );
		var random = new Random( 5 );
		w.Put( 7, P, 0, "water", 9 ); w.Put( 8, P, 0, "water", 8 );
		w.Game.Give( 7, "ak", 10 ); w.Store( 7 );
		for ( int step = 0; step < 250; step++ )
		{
			long id = random.Next( 7, 9 );
			int action = random.Next( 0, 10 );
			if ( action < 6 ) w.Move( id, random.Next( 0, 4 ), random.Next( 0, 9 ), random.Next( 0, 4 ), random.Next( 0, 9 ), random.Next( 1, 5 ) );
			else if ( action == 6 ) w.Use( id, G, random.Next( 0, 9 ) );
			else if ( action == 7 ) w.Press( id, random.Next( 1, 10 ) );
			else OpenChest( w, id );
			if ( step % 50 == 49 ) { foreach ( var player in w.Game.All.Values ) player.Weapons.Clear(); Restart( w ); }
			OpenChest( w, 7 );
			var all = w.Host.Find( 7 ).Everything().Concat( w.Host.Find( 8 ).Everything() ).Concat( w.Host.Find( 7 ).Bag.Slots.Where( x => x != null ) ).ToList();
			int water = all.Where( x => x.Id == "water" ).Sum( x => x.Count );
			// L'eau bue par « Utiliser » n'existe pas ici : seules les cases du coffre sont utilisées.
			Check( water == 17 && all.Count( x => x.Id == "ak" ) == 1, "étape " + step + " : " + water );
		}
	} );

	// --- Objets déclarés par les autres modules, et échange groupé.

	static UixItem Cloth() => new UixItem { Id = "tissu", Label = "Tissu", Description = "Un coupon de tissu.", Category = "Ressource", Icon = "icons/tissu.png", MaxStack = 20, Weight = 100, Price = 10 };

	public static void T110_objet_declare_par_un_autre_module() => InScene( () =>
	{
		var w = Start( 7 );
		Check( w.Game.Catalog.Find( "tissu" ) == null, "inconnu au départ" );
		Check( UixCatalog.Declare( "union-fabrication", Cloth() ) == null, "accepté" );
		Check( w.Game.Catalog.Find( "tissu" ).Label == "Tissu" && new UixCatalog().Find( "tissu" ) != null && UixCatalog.Lookup( "tissu" ) != null && UixCatalog.Lookup( "bread" ).Label == "Pain" && UixCatalog.Lookup( "rien" ) == null, "connu partout, même d'un catalogue déjà créé" );
		Check( w.Game.Catalog.Items.Count( x => x.Id == "tissu" ) == 1 && w.Game.Catalog.Items.Any( x => x.Id == "bread" ), "à la suite des objets Union" );
		w.Put( 7, P, 0, "tissu", 15 );
		w.Put( 7, P, 1, "tissu", 10 );
		w.Move( 7, P, 1, P, 0, 10 );
		Check( w.Show( 7, P ).StartsWith( "tissu20,tissu5" ), "s'empile comme les autres : " + w.Show( 7, P ) );
		Check( w.Host.View( 7 ).Pocket[0].Label == "Tissu" && !w.Host.View( 7 ).Pocket[0].Usable && w.Host.View( 7 ).Weight == 2500, "nom et poids" );
		w.Crash(); w.Advance();
		Check( w.Show( 7, P ).StartsWith( "tissu20,tissu5" ), "gardé après un redémarrage" );
		w = Shop( 7 );
		Check( w.Host.View( 7 ).Shop.Offers.Any( x => x.Item.Id == "tissu" && x.Price == 10 ), "en vente chez le vendeur" );
		w.Game.Wallets[7] = 1000;
		Check( Buy( w, 7, "tissu", 3, false ).Contains( "Tissu" ) && w.Host.Find( 7 ).Everything().Where( x => x.Id == "tissu" ).Sum( x => x.Count ) == 3, "acheté" );
	} );

	public static void T111_declarations_refusees()
	{
		var w = Start( 7 );
		string Try( string module, Action<UixItem> change )
		{
			var item = Cloth();
			change( item );
			return UixCatalog.Declare( module, item );
		}
		Check( Try( "a", x => x.Id = "bread" ) != null && w.Game.Catalog.Find( "bread" ).Label == "Pain", "un objet Union ne se remplace pas" );
		Check( Try( "a", x => x.Id = "" ) != null && Try( "a", x => x.Id = "Tissu Bleu" ) != null && Try( "a", x => x.Id = null ) != null, "identifiant" );
		Check( Try( "a", x => x.Label = " " ) != null && Try( "", x => { } ) != null && UixCatalog.Declare( "a", null ) != null, "nom, module ou objet absent" );
		Check( Try( "a", x => x.IsWeapon = true ) != null && Try( "a", x => x.PackTier = "basic" ) != null, "ni arme ni sac" );
		Check( Try( "a", x => x.MaxStack = 0 ) != null && Try( "a", x => x.Weight = -1 ) != null, "pile ou poids impossible" );
		Check( Try( "a", x => { } ) == null && Try( "b", x => x.Label = "Autre" ) != null && w.Game.Catalog.Find( "tissu" ).Label == "Tissu", "déjà à un autre module" );
		Check( Try( "a", x => x.Label = "Tissu bleu" ) == null && w.Game.Catalog.Find( "tissu" ).Label == "Tissu bleu" && w.Game.Catalog.Items.Count( x => x.Id == "tissu" ) == 1, "le même module met à jour le sien" );
	}

	static List<UixStack> Wants( string id, int count ) => new List<UixStack> { new UixStack { Id = id, Count = count } };
	static UixStack Gives( string id, int count ) => new UixStack { Id = id, Count = count };

	public static void T112_echange_groupe()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "water", 3 ); w.Put( 7, B, 0, "water", 4 ); w.Put( 7, H, 2, "bread", 2 );
		var wants = Wants( "water", 6 );
		wants.Add( new UixStack { Id = "bread", Count = 1 } );
		int revision = w.Rev( 7 );
		Check( w.Host.Exchange( 7, wants, Gives( "radio", 1 ), false ) == null && w.Rev( 7 ) == revision && w.Show( 7, P ).StartsWith( "water3" ), "à blanc : possible, et rien ne change" );
		Check( w.Host.Exchange( 7, wants, Gives( "radio", 1 ), true ) == null, "fait" );
		var all = w.Host.Find( 7 ).Everything();
		Check( all.Where( x => x.Id == "water" ).Sum( x => x.Count ) == 1 && all.Where( x => x.Id == "bread" ).Sum( x => x.Count ) == 1 && all.Count( x => x.Id == "radio" && x.Label == "Radio" ) == 1, "six eaux et un pain contre une radio" );
		Check( w.Rev( 7 ) > revision, "le joueur voit le changement" );
		w.Crash(); w.Advance();
		Check( w.Host.Find( 7 ).Everything().Count( x => x.Id == "radio" ) == 1, "enregistré" );
	}

	public static void T113_echange_refuse_sans_rien_changer()
	{
		var w = Start( 7 );
		w.Put( 7, P, 0, "water", 3 );
		string before = w.Show( 7, P );
		Check( w.Host.Exchange( 7, Wants( "water", 4 ), Gives( "radio", 1 ), true ) != null && w.Show( 7, P ) == before, "il manque une eau" );
		Check( w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "inconnu", 1 ), true ) != null && w.Host.Exchange( 7, Wants( "water", 0 ), Gives( "radio", 1 ), true ) != null
			&& w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "radio", 0 ), true ) != null && w.Host.Exchange( 7, Wants( "water", -5 ), Gives( "radio", 1 ), true ) != null, "objet inconnu ou quantité nulle" );
		Check( w.Host.Exchange( 99, Wants( "water", 1 ), Gives( "radio", 1 ), true ) != null, "joueur inconnu" );
		w.Game.All[7].Able = false;
		Check( w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "radio", 1 ), true ) != null, "menotté" );
		w.Game.All[7].Able = true;
		FileSystem.Data.CreateDirectory( UixStore.PathFor( 7 ) + ".0" );
		Check( w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "radio", 1 ), true ) != null && w.Show( 7, P ) == before, "disque en panne : rien n'a changé" );
	}

	public static void T114_echange_et_place()
	{
		var w = Start( 7 );
		for ( int i = 0; i < 9; i++ ) w.Put( 7, H, i, "keys", 1 );
		for ( int i = 0; i < 6; i++ ) { w.Put( 7, P, i, "keys", 1 ); w.Put( 7, B, i, "keys", 1 ); }
		w.Put( 7, P, 3, "water", 2 );
		Check( w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "radio", 1 ), true ) != null && w.Show( 7, P ).Contains( "water2" ), "plein : refusé" );
		Check( w.Host.Exchange( 7, Wants( "water", 2 ), Gives( "radio", 1 ), true ) == null && w.Show( 7, P ).Contains( "radio1" ), "la place libérée par les ingrédients sert" );
	}

	public static void T115_echange_ne_prend_pas_une_arme_sortie()
	{
		var w = WithGun( 7 );
		w.Press( 7, 1 );
		Check( w.Host.Exchange( 7, Wants( "ak", 1 ), Gives( "radio", 1 ), true ) != null && w.Total( 7, "ak" ) == 1 && w.Save( 7 ).Drawn == 0, "une arme n'est pas un ingrédient" );
		w.Put( 7, P, 0, "water", 1 );
		Check( w.Host.Exchange( 7, Wants( "water", 1 ), Gives( "radio", 1 ), true ) == null && w.Save( 7 ).Drawn == 0 && w.Game.All[7].Held != null, "l'arme reste en main pendant l'échange" );
	}
}
