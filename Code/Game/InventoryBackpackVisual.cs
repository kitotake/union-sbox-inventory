using System;
using Sandbox;

namespace UnionInventory;

public sealed partial class InventoryComponent
{
	[Property] public SkinnedModelRenderer CharacterBody { get; set; }
	[Property] public Model BackpackModel { get; set; }
	[Property] public bool BackpackUsesBoneMerge { get; set; } = true;
	[Property] public string BackpackBone { get; set; } = "spine_2";
	[Property] public Vector3 BackpackOffset { get; set; }
	[Property] public Angles BackpackAngles { get; set; }

	[Sync( SyncFlags.FromHost )] public bool BackpackVisible { get; private set; }
	public int SelectedHand { get; private set; }
	/// <summary>Objet de la main active, disponible côté hôte.</summary>
	public ItemType SelectedHandType => Hands.Slots[SelectedHand]?.Type;
	public float LastHandSelectionTime { get; private set; } = -1000f;
	public event Action<InventoryComponent, int> HandSelected;
	GameObject _backpackVisual;
	SkinnedModelRenderer _body;
	bool _awaitingHandSelection;

	protected override void OnUpdate()
	{
		UpdateBackpackVisual();
		if ( IsProxy ) return;
		ReadHotbarKeys();
		ApplyScrolledHand();
	}

	/// <summary>Un champ de saisie (chat, recherche, panel) a le clavier. Les boutons ne comptent pas.</summary>
	internal static bool TextInputFocused => Sandbox.UI.InputFocus.Current is Sandbox.UI.TextEntry;

	void ReadHotbarKeys()
	{
		// Sans vue reçue, le contenu des cases est inconnu : aucune action.
		if ( TextInputFocused || View?.Hands is not { } hands ) return;
		if ( SharedDigitKeys && Input.Keyboard.Down( GameKeyModifier ) ) return;
		if ( KeysReserved?.Invoke( this ) == true ) return;
		for ( int i = 0; i < HandCount && i < hands.Length; i++ )
		{
			if ( !Input.Keyboard.Pressed( (i + 1).ToString() ) ) continue;
			_handScrolled = false;
			SelectHand( i );
			// Case vide : l'arme sortie est rangée, comme en passant à une autre case.
			if ( !InventoryMenuOpen && (hands[i] != null || DrawnHand >= 0) ) EquipHandRequest?.Invoke( this, i );
			break;
		}
	}

	const float ScrollSettleSeconds = 0.2f;
	bool _handScrolled;

	/// <summary>Molette : la barre bouge aussitôt ; l'hôte n'est prévenu qu'une fois la molette arrêtée.</summary>
	public void ScrollHand( int step )
	{
		if ( IsProxy || Blocked || KeysReserved?.Invoke( this ) == true ) return;
		SelectedHand = (SelectedHand + step + HandCount) % HandCount;
		_awaitingHandSelection = true;
		_handScrolled = true;
		LastHandSelectionTime = RealTime.Now;
		Version++;
	}

	void ApplyScrolledHand()
	{
		if ( !_handScrolled || RealTime.Now - LastHandSelectionTime < ScrollSettleSeconds ) return;
		_handScrolled = false;
		int index = SelectedHand;
		SelectHand( index );
		// Revenir sur la case de l'arme sortie ne doit pas la ranger.
		if ( InventoryMenuOpen || index == DrawnHand || View?.Hands is not { } hands ) return;
		if ( hands[index] != null || DrawnHand >= 0 ) EquipHandRequest?.Invoke( this, index );
	}

	public void SelectHand( int index )
	{
		if ( index < 0 || index >= HandCount || IsProxy || Blocked ) return;
		SelectedHand = index;
		_awaitingHandSelection = true;
		LastHandSelectionTime = RealTime.Now;
		Version++;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyHandSelection( index );
		else RequestSelectHand( index );
	}

	[Rpc.Host]
	public void RequestSelectHand( int index )
	{
		if ( Allowed() ) ApplyHandSelection( index );
	}

	void ApplyHandSelection( int index )
	{
		if ( index < 0 || index >= HandCount || !IsReady ) return;
		// Refusé (mort, entravé) : le client reçoit l'état réel.
		if ( Blocked )
		{
			if ( Network.Owner != null ) RestoreHand( SelectedHand );
			Push();
			return;
		}
		SelectedHand = index;
		_awaitingHandSelection = false;
		HandSelected?.Invoke( this, index );
		SaveCharacterChange();
		Push();
	}

	// Demande refusée : le propriétaire abandonne sa sélection anticipée sans attendre.
	[Rpc.Owner]
	void RestoreHand( int index )
	{
		if ( Rpc.Caller != null && !Rpc.Caller.IsHost ) return;
		_awaitingHandSelection = false;
		ApplyHandView( index );
		Version++;
	}

	void NotifyHandIfChanged( int previousRevision )
	{
		if ( Hands.Revision( SelectedHand ) != previousRevision )
			HandSelected?.Invoke( this, SelectedHand );
	}

	void ApplyHandView( int index )
	{
		if ( index < 0 || index >= HandCount ) return;
		if ( _awaitingHandSelection && SelectedHand != index && RealTime.Now - LastHandSelectionTime < 2f ) return;
		SelectedHand = index;
		_awaitingHandSelection = false;
	}

	void ClearBackpackVisual()
	{
		if ( _backpackVisual.IsValid() ) _backpackVisual.Destroy();
		_backpackVisual = null;
		_body = null;
	}

	void UpdateBackpackVisual()
	{
		if ( !BackpackVisible )
		{
			if ( _backpackVisual.IsValid() ) ClearBackpackVisual();
			return;
		}
		if ( _backpackVisual.IsValid() && (!_body.IsValid() || (CharacterBody.IsValid() && _body != CharacterBody)) )
			ClearBackpackVisual();
		if ( _backpackVisual.IsValid() ) return;
		_body = CharacterBody.IsValid() ? CharacterBody : Components.GetInDescendantsOrSelf<SkinnedModelRenderer>();
		if ( !_body.IsValid() ) return;
		var model = BackpackModel ?? Model.Load( "models/clothing/community/tactical_backpack/tactical_backpack_male.vmdl" );
		if ( model == null ) return;
		GameObject parent = _body.GameObject;
		if ( !BackpackUsesBoneMerge )
		{
			_body.CreateBoneObjects = true;
			parent = _body.GetBoneObject( BackpackBone );
			if ( !parent.IsValid() ) return;
		}
		_backpackVisual = new GameObject( parent, true, "Backpack" );
		_backpackVisual.LocalPosition = BackpackOffset;
		_backpackVisual.LocalRotation = Rotation.From( BackpackAngles );
		if ( BackpackUsesBoneMerge )
		{
			var renderer = _backpackVisual.Components.Create<SkinnedModelRenderer>();
			renderer.Model = model;
			renderer.BoneMergeTarget = _body;
		}
		else _backpackVisual.Components.Create<ModelRenderer>().Model = model;
	}

	protected override void OnDisabled() => ClearBackpackVisual();
	protected override void OnDestroy() => ClearBackpackVisual();
}
