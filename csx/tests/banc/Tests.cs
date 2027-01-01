using System.Reflection; using Sandbox; using Sandbox.Engine; using Sandbox.Internal; using Sandbox.UI; using SceneTests;
static partial class Banc {
 static Type T(string n)=>Game.TypeLibrary.GetType(n)?.TargetType ?? throw new Exception("type de script absent : "+n);
 static object F(object o,string n)=>Get(o,n);
 static object Call(object o,string n,params object[] a){ try{ return (o as Type??o.GetType()).GetMethod(n,All).Invoke(o is Type?null:o,a);}catch(TargetInvocationException e){ throw e.InnerException; } }
 static void Check(bool v,string m){ if(!v) throw new Exception(m); }
 // Un test « async Task » est suivi jusqu'au bout, dans une scène : Game.Scripting.Tick() reprend les await, comme le moteur à chaque image.
 static void Tick()=>typeof(ScriptSystem).GetMethod("Tick",All).Invoke(Game.Scripting,null);
 static void Suivre(Func<object> test){ var scene=new Scene(); using var _=scene.Push(); if(test() is not Task t) throw new Exception("test async attendu");
  var fin=DateTime.UtcNow.AddSeconds(15); while(!t.IsCompleted){ Check(DateTime.UtcNow<fin,"le test ne se termine pas"); Thread.Sleep(5); Tick(); } t.GetAwaiter().GetResult(); }

 // Deux machines : le serveur (Host) et un joueur (Client), reliés par le code réseau du moteur.
 class Net : IDisposable { public Scene Scene; public IDisposable Scope; public ClientAndHost Peers; public Component Service; public object Game_, Host; public long Client;
  public Net(){ Scene=new Scene(); Scope=Scene.Push(); Peers=new ClientAndHost(Game.TypeLibrary); Peers.BecomeHost(); Identites(); Client=(long)Peers.Client.SteamId;
   var go=new GameObject(Scene); go.Enabled=true; Service=go.Components.Create(Game.TypeLibrary.GetType("UixService"),false); go.NetworkSpawn((Connection)null);
   Game_=Activator.CreateInstance(T("UixFakeGame")); Call(Service,"StartHost",Game_); Host=F(Service,"Host");
   Call(Game_,"Join",Client); Call(Host,"Tick",100.0); }
  // Sans Steam, toutes les connexions du banc portent le même SteamId et l'hôte vaut 0. En réalité chacune a le sien, et chaque joueur
  // reçoit la table des connexions du serveur : on rétablit les deux, sinon le serveur répond à la mauvaise machine.
  void Identites(){ const long serveur=76561198000000001, joueur=76561198000000042; var hote=(NetworkSystem)Get(Peers,"_hostSystem"); var client=(NetworkSystem)Get(Peers,"_clientSystem");
   foreach(var i in hote.ConnectionInfo.All.Values) i.SteamId=i.ConnectionId==Peers.Client.Id?joueur:serveur;
   Peers.Host.HostSteamId=serveur; (client.ConnectionInfo.Get(Peers.Client.Id)??client.ConnectionInfo.Add(Peers.Client)).SteamId=joueur; }
  public void AsClient(Action a){ Peers.BecomeClient(); Peers.Host.Messages.Clear(); a(); Peers.BecomeHost(); Peers.ProcessMessages(); }
  public void Deliver(){ Peers.BecomeClient(); Peers.ProcessMessages(); Peers.Client.Messages.Clear(); Peers.BecomeHost(); }
  public int Rev=>(int)F(Call(Host,"Find",Client),"Revision");
  public void Dispose(){ Peers.Dispose(); Scope.Dispose(); } }

 static void N01_le_joueur_recoit_son_inventaire(){ using var n=new Net(); SetField(n.Service,"View",null); n.Peers.Client.Messages.Clear();
  n.AsClient(()=>Call(n.Service,"AskView")); Check(n.Peers.Client.Messages.Count>0,"le serveur répond"); Check(F(n.Service,"View")==null,"rien avant réception"); n.Deliver();
  var v=F(n.Service,"View"); Check(v!=null&&(bool)F(v,"Ready")&&((Array)F(v,"Hands")).Length==9&&((Array)F(v,"Pocket")).Length==6&&((Array)F(v,"Pack")).Length==6,"vue complète reçue"); }
 static void N06_sacs_portes_sur_le_reseau(){ using var n=new Net(); var net=F(n.Service.GameObject,"_net"); var attendu=(string)F(n.Service,"Worn"); Check(attendu==n.Client+":basic","publié par le serveur : "+attendu);
  var octets=(byte[])Call(net,"WriteDataTable",true); T("UixService").GetProperty("Worn").SetValue(n.Service,""); Check((string)F(n.Service,"Worn")=="","effacé avant lecture");
  n.Peers.BecomeClient(); Call(net,"ReadDataTable",octets,null,n.Peers.Host); n.Peers.BecomeHost(); Check((string)F(n.Service,"Worn")==attendu,"relu depuis la table réseau : "+F(n.Service,"Worn")); }
 static void N02_touche_pressee_chez_le_joueur_executee_par_le_serveur(){ using var n=new Net(); Call(n.Game_,"Give",n.Client,"ak",17);
  n.AsClient(()=>Call(n.Service,"AskStore",n.Rev)); Check(((Array)F(F(Call(n.Host,"Find",n.Client),"Save"),"Hands")).GetValue(0)!=null,"rangée par le serveur"); n.Deliver();
  n.AsClient(()=>{ Call(n.Service,"PressHand",0); Check((int)F(F(Call(n.Host,"Find",n.Client),"Save"),"Drawn")==-1,"le joueur n'a rien changé lui-même"); });
  Check((int)F(F(Call(n.Host,"Find",n.Client),"Save"),"Drawn")==0,"sortie par le serveur"); n.Deliver(); Check((int)F(F(n.Service,"View"),"Drawn")==0,"le joueur voit l'arme sortie"); }
 static void N03_admin_distant_sans_rang_refuse(){ using var n=new Net(); n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(n.Service,"AskAdmin")); n.Deliver();
  var a=F(n.Service,"Admin"); Check(a!=null&&!(bool)F(a,"Allowed"),"refus"); Check(((System.Collections.ICollection)F(a,"Players")).Count==0,"aucun nom de joueur transmis"); }
 static void N04_admin_distant_avec_rang_accepte(){ using var n=new Net(); ((HashSet<string>)F(n.Game_,"Permissions")).Add(n.Client+":union-inventory.admin"); n.Peers.Client.Messages.Clear();
  n.AsClient(()=>Call(n.Service,"AskAdmin")); n.Deliver(); var a=F(n.Service,"Admin"); Check((bool)F(a,"Allowed")&&((System.Collections.ICollection)F(a,"Players")).Count==1,"liste reçue"); }
 static void N05_un_joueur_ne_peut_pas_imiter_le_serveur(){ using var n=new Net(); long serveur=(long)n.Peers.Host.SteamId; const string faux="{\"Allowed\":true}";
  // Témoin : le serveur, lui, a le droit d'appeler cette méthode.
  Call(n.Service,"ReceiveAdmin",serveur,faux); Check((int)F(n.Service,"AdminVersion")==1,"témoin : appel du serveur accepté");
  n.Peers.BecomeClient(); n.Peers.Host.Messages.Clear(); Call(n.Service,"ReceiveAdmin",serveur,faux); n.Peers.BecomeHost(); SetField(n.Service,"AdminVersion",0); n.Peers.ProcessMessages();
  Check((int)F(n.Service,"AdminVersion")==0,"appel du joueur rejeté par le serveur"); }
 static void SetField(object o,string n,object v)=>o.GetType().GetField(n,All).SetValue(o,v);

 static void R01_vrai_RankSystem_DXRP(){ var scene=new Scene(); using var _=scene.Push(); var rt=Dxrp.GetType("Dxura.RP.Game.RankSystem"); var go=new GameObject(scene);
  var rs=go.Components.Create(Game.TypeLibrary.GetType(rt),true); var single=rt.BaseType; while(single!=null&&single.GetProperty("Instance",All)==null) single=single.BaseType; 
  if(single.GetProperty("Instance",All).GetValue(null)==null) single.GetProperty("Instance",All).GetSetMethod(true).Invoke(null,new object[]{rs});
  var dt=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("Dxura.RP.Shared.RankDto")).First(t=>t!=null);
  object Rank(string perm){ var r=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(dt); dt.GetProperty("Id").SetValue(r,Guid.NewGuid()); dt.GetProperty("Name").SetValue(r,"x"); dt.GetProperty("Permissions").SetValue(r,new List<string>{perm}); return r; }
  var ranks=Get(rs,"Ranks"); var assign=Get(rs,"RankAssignments"); void Assign(long id,object r){ var g=dt.GetProperty("Id").GetValue(r); ranks.GetType().GetMethod("Add",new[]{typeof(Guid),dt}).Invoke(ranks,new[]{g,r}); assign.GetType().GetMethod("Add",new[]{typeof(long),typeof(List<Guid>)}).Invoke(assign,new object[]{id,new List<Guid>{(Guid)g}}); }
  Assign(1,Rank("union-inventory.admin")); Assign(2,Rank("union-inventory.*")); Assign(3,Rank("autre.chose")); Assign(4,Rank("!union-inventory.admin"));
  var host=Activator.CreateInstance(T("UixHost"),Activator.CreateInstance(T("UixDxrpGame"))); bool Ok(long id)=>(bool)Call(Activator.CreateInstance(T("UixDxrpGame")),"HasPermission",id,"union-inventory.admin");
  Check(Ok(1),"permission exacte"); Check(Ok(2),"permission générique"); Check(!Ok(3),"autre rang refusé"); Check(!Ok(4),"interdiction explicite"); Check(!Ok(5),"joueur sans rang refusé"); }

 // Chemins réellement parcourus par le moteur. Sans eux, un type refusé par Breen n'est vu que sur un vrai serveur.
 static void R02_numero_de_serie_range_avec_l_arme(){ var scene=new Scene(); using var _=scene.Push(); var g=T("UixDxrpGame");
  Component Arme(){ var go=new GameObject(scene,false); return go.Components.Create(Game.TypeLibrary.GetType("Dxura.RP.Game.Equipment"),false); }
  string Etiquettes(Component a)=>string.Join(",",a.GameObject.Tags.TryGetAll().Where(x=>x.StartsWith("serie-")));
  string Ressortie(string data){ var a=Arme(); Call(g,"MarkDrawn",a,data); return Etiquettes(a); }
  var arme=Arme(); var sans=(string)Call(g,"Capture",arme); Check(Ressortie(sans)=="serie-aucune","sans numéro : "+Ressortie(sans));
  arme.GameObject.Tags.Add("serie-uw-0d94e125f3"); var avec=(string)Call(g,"Capture",arme); Check(Ressortie(avec)=="serie-uw-0d94e125f3","numéro rendu : "+Ressortie(avec)+" "+avec);
  Check(Ressortie(null)=="serie-aucune"&&Ressortie("{")=="serie-aucune"&&Ressortie("{\"Ammo\":5,\"Reserve\":7}")=="serie-aucune","achat, état illisible, ancienne sauvegarde");
  var neuve=Arme(); Call(g,"MarkDrawn",neuve,(object)null); Check(Ressortie((string)Call(g,"Capture",neuve))=="serie-aucune","« aucune » n'est pas un numéro"); }
 static void S01_demarrage_et_boucle_du_serveur(){ var scene=new Scene(); using var _=scene.Push(); var go=new GameObject(scene); var sv=go.Components.Create(Game.TypeLibrary.GetType("UixService"),false);
  Call(sv,"OnStart"); Check(F(sv,"Host")!=null,"serveur d'inventaire créé"); Call(sv,"OnUpdate"); Call(sv,"OnUpdate"); Call(sv,"OnDestroy"); }
 static void S02_lecture_des_touches(){ var scene=new Scene(); using var _=scene.Push(); var go=new GameObject(scene); var sv=go.Components.Create(Game.TypeLibrary.GetType("UixService"),false);
  SetField(sv,"View",Vue("null,null,"));
  Call(sv,"Sandbox.Component+ISceneStage.Start"); Call(sv,"ReadWheel"); Check(!(bool)Call(sv,"Typing"),"personne n'écrit");
  var champ=new GameObject(scene).Components.Create<ScreenPanel>(); Call(sv,"Typing"); }

 static void U01_panel_F6(){ var scene=new Scene(); using var _=scene.Push(); var go=new GameObject(scene); var sv=go.Components.Create(Game.TypeLibrary.GetType("UixService"),false);
  var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); var all=()=>hud.Descendants.ToList(); Check(all().Count(p=>p.HasClass("hotbar-slot"))==9&&all().Count(p=>p.HasClass("slot")&&!p.HasClass("hidden"))==15,"9 cases de barre, 15 cases d'inventaire"); var adm=all().First(p=>p.HasClass("uix-admin"));
  Call(hud,"Refresh"); Check(!adm.HasClass("open"),"fermé au départ");
  SetField(sv,"AdminOpen",true); SetField(sv,"AdminVersion",1); SetField(sv,"Admin",Json.Deserialize("{\"Allowed\":true,\"Notice\":\"1 joueur(s)\",\"Players\":[{\"SteamId\":7,\"Name\":\"Lina\",\"State\":\"sauvegardé\",\"Used\":3,\"Drawn\":\"AK\"}]}",T("UixAdminView")));
  Call(hud,"Refresh"); Check(adm.HasClass("open"),"ouvert"); Check(all().Count(p=>p.HasClass("uix-row"))==1&&all().OfType<Label>().Any(l=>l.Text=="Lina"),"ligne du joueur affichée");
  SetField(sv,"View",Vue("null,"+Case("AK",1)+",")); SetField(sv,"Selected",1); Call(hud,"Refresh"); Check(all().Where(p=>p.HasClass("hotbar-slot")).ElementAt(1).HasClass("is-active"),"case choisie surlignée");
  SetField(sv,"AdminOpen",false); Call(hud,"Refresh"); Check(!adm.HasClass("open"),"refermé"); }

 static object Vue(string deuxPremieres)=>Json.Deserialize("{\"Ready\":true,\"Revision\":1,\"Drawn\":-1,\"Hands\":["+deuxPremieres+"null,null,null,null,null,null,null],\"Pocket\":[null,null,null,null,null,null],\"Pack\":[null,null,null,null,null,null],\"MaxWeight\":20000,\"PackMaxWeight\":15000}",T("UixView"));
 static string Case(string nom,int n)=>"{\"Id\":\"x\",\"Label\":\""+nom+"\",\"Count\":"+n+",\"MaxStack\":5,\"Weight\":300,\"Usable\":true,\"CanSplit\":true}";

 // L'interface ouverte : chaque geste envoie la bonne demande, exécutée ici par un vrai serveur d'inventaire.
 static void U02_glisser_deposer_dans_l_interface(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv);
  var inv=Call(n.Host,"Find",n.Client); object Pile(int zone,int i)=>((Array)Call(inv,"Slots",zone)).GetValue(i);
  var pain=Activator.CreateInstance(T("UixStack")); T("UixStack").GetProperty("Id").SetValue(pain,"bread"); T("UixStack").GetProperty("Label").SetValue(pain,"Pain"); T("UixStack").GetProperty("Count").SetValue(pain,3); ((Array)Call(inv,"Slots",1)).SetValue(pain,0);
  void Recevoir(){ n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(sv,"AskView")); n.Deliver(); Call(hud,"Tick"); }
  SetField(sv,"MenuOpen",true); Recevoir(); var fen=hud.Descendants.First(p=>p.HasClass("dual-root")); Check(!fen.HasClass("hidden"),"fenêtre ouverte");
  Check(hud.Descendants.OfType<Label>().Any(l=>l.Text=="3x"),"quantité affichée");
  n.AsClient(()=>{ Call(hud,"BeginDrag",1,0); Call(hud,"MoveDrag",new Vector2(10,10),80f); Check((bool)F(hud,"Dragging"),"image sous la souris"); Check(hud.Descendants.First(p=>p.HasClass("drop-zone")).HasClass("is-visible"),"zone de jet visible"); Call(hud,"EndDrag"); Call(hud,"DropOn",2,3); });
  Check(Pile(1,0)==null&&Pile(2,3)!=null,"déplacé dans le sac par le serveur"); n.Deliver(); Call(hud,"Tick"); Check(!(bool)F(hud,"Busy")&&hud.Descendants.OfType<Label>().Any(l=>l.HasClass("notice")&&l.Text=="Objet déplacé"),"réponse affichée");
  n.AsClient(()=>{ Call(hud,"BeginDrag",2,3); Call(hud,"EndDrag"); Call(hud,"DropOnGround"); }); Check(Pile(2,3)==null&&((System.Collections.ICollection)F(n.Game_,"Ground")).Count==1,"jeté au sol"); n.Deliver(); Call(hud,"Tick");
  // Le pain revient : bouton Séparer, infobulle.
  T("UixStack").GetProperty("Count").SetValue(pain,3); ((Array)Call(inv,"Slots",1)).SetValue(pain,0); Recevoir(); Call(hud,"Press",1,0); Call(hud,"Tick"); var bouton=hud.Descendants.OfType<Label>().First(l=>l.Text=="Séparer"); Call(bouton,"OnEvent",new PanelEvent("onclick",bouton)); Call(hud,"Tick"); Check(!hud.Descendants.First(p=>p.HasClass("dialog")).HasClass("hidden"),"fenêtre Séparer");
  var bulle=(Panel)Call(hud,"TooltipFor",Call(hud,"At",1,0)); Check(bulle.Descendants.OfType<Label>().Any(l=>l.Text=="900 g"),"poids de la pile dans l'infobulle");
  ((Array)Call(inv,"Slots",1)).SetValue(null,0); Recevoir();
  Call(hud,"BeginDrag",1,0); Call(hud,"MoveDrag",new Vector2(10,10),80f); Check(!(bool)F(hud,"Dragging"),"une case vide ne se tire pas");
  SetField(sv,"MenuOpen",false); Call(hud,"Tick"); Check(fen.HasClass("hidden"),"refermée"); }
 static void U04_fouille_et_raretes(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); int Cases()=>hud.Descendants.Count(p=>p.HasClass("slot")&&!p.HasClass("hidden"));
  void Recevoir(){ n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(sv,"AskView")); n.Deliver(); Call(hud,"Tick"); }
  object Neuf(string t,params (string,object)[] v){ var o=Activator.CreateInstance(T(t)); foreach(var (k,x) in v) if(T(t).GetProperty(k) is {} p) p.SetValue(o,x); else SetField(o,k,x); return o; }
  var inv=Call(n.Host,"Find",n.Client); Recevoir(); Check(Cases()==21&&!(bool)F(sv,"MenuOpen"),"9 + 6 + 6 cases");
  var tier=T("UixPacks").GetMethod("Find").Invoke(null,new object[]{"improved"}); var cases=Array.CreateInstance(T("UixStack"),12); cases.SetValue(Neuf("UixStack",("Id","dirty_money"),("Label","Argent sale"),("Count",900)),0);
  var sac=Neuf("UixBag",("Owner",5L),("Tier",tier),("Slots",cases)); Call(n.Host,"OpenBag",n.Client,sac,9999.0); Recevoir();
  Check((bool)F(sv,"MenuOpen"),"la fouille ouvre l'inventaire"); var droite=hud.Descendants.First(p=>p.HasClass("right-panel")); Check(!droite.HasClass("hidden")&&Cases()==33,"12 cases de plus"); Check(hud.Descendants.OfType<Label>().Any(l=>l.Text=="Fouille : Sac amélioré"),"titre");
  var bulle=(Panel)Call(hud,"TooltipFor",Call(hud,"At",3,0)); Check(bulle.Descendants.OfType<Label>().Any(l=>l.Text=="Illégal")&&bulle.Descendants.Any(p=>p.HasClass("rarity-0")),"illégal et rareté dans l'infobulle");
  n.AsClient(()=>{ Call(hud,"BeginDrag",3,0); Call(hud,"EndDrag"); Call(hud,"DropOn",1,4); }); n.Deliver(); Call(hud,"Tick"); Check(cases.GetValue(0)==null&&((Array)Call(inv,"Slots",1)).GetValue(4)!=null,"glissé du sac vers une poche");
  var prendre=hud.Descendants.OfType<Label>().First(l=>l.Text=="Prendre le sac"); Check(prendre.HasClass("disabled"),"déjà un sac"); T("UixSave").GetProperty("Pack").SetValue(F(inv,"Save"),null); Recevoir(); Call(hud,"Tick"); Check(!prendre.HasClass("disabled"),"sans sac : possible");
  n.AsClient(()=>Call(prendre,"OnEvent",new PanelEvent("onclick",prendre))); n.Deliver(); Call(hud,"Tick"); Check((bool)F(sac,"Gone")&&((Array)Call(inv,"Slots",2)).Length==12&&droite.HasClass("hidden"),"sac pris, fouille fermée");
  // F7, onglet Objets.
  SetField(sv,"Admin",Call(n.Host,"AdminView",n.Client,true)); SetField(sv,"AdminVersion",5); SetField(sv,"AdminOpen",true); Call(hud,"Tick"); var onglet=hud.Descendants.OfType<Label>().First(l=>l.Text=="Objets"); Call(onglet,"OnEvent",new PanelEvent("onclick",onglet)); Call(hud,"Tick");
  Check(hud.Descendants.OfType<Label>().Any(l=>l.Text=="Légendaire"&&l.HasClass("rarity-4"))&&hud.Descendants.OfType<Label>().Any(l=>l.Text=="Illégal"&&l.HasClass("illegal")),"raretés et légalité réglables"); }
 static void U05_boutique(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); var g=n.Game_;
  void Clic(string texte){ var b=hud.Descendants.OfType<Label>().First(l=>l.Text==texte); n.AsClient(()=>Call(b,"OnEvent",new PanelEvent("onclick",b))); n.Deliver(); Call(hud,"Tick"); }
  Label Texte(string t)=>hud.Descendants.OfType<Label>().FirstOrDefault(l=>l.Text==t);
  ((Dictionary<long,long>)F(g,"Banks"))[n.Client]=8100; Call(n.Host,"AdminPlaceSeller",n.Client,true,""); var pnj=((System.Collections.IList)F(g,"Sellers"))[0];
  n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(sv,"AskView")); n.Deliver(); Call(hud,"Tick"); var etal=hud.Descendants.First(p=>p.HasClass("shop")); Check(etal.HasClass("hidden"),"fermé au départ");
  Call(n.Host,"OpenShop",n.Client,pnj,9999.0); n.Deliver(); Call(hud,"Tick"); Check((bool)F(sv,"MenuOpen")&&!etal.HasClass("hidden"),"étal ouvert"); Check(hud.Descendants.Count(p=>p.HasClass("offer"))==8,"8 articles"); Check(Texte("8 000 $")!=null,"prix lisible");
  var payer=Texte("Payer par la banque"); Check(payer.HasClass("disabled"),"rien de choisi"); Call(hud,"ChooseOffer","water"); Call(hud,"Tick"); var plus=hud.Descendants.First(p=>p.HasClass("order")).Descendants.OfType<Label>().First(l=>l.Text=="+"); Call(plus,"OnEvent",new PanelEvent("onclick",plus)); Call(hud,"Tick");
  Check(!payer.HasClass("disabled")&&Texte("Payer en liquide").HasClass("disabled"),"liquide insuffisant grisé"); Clic("Payer par la banque");
  Check(((Dictionary<long,long>)F(g,"Banks"))[n.Client]==8080,"2 eaux payées : "+((Dictionary<long,long>)F(g,"Banks"))[n.Client]); Check(hud.Descendants.OfType<Label>().Any(l=>l.HasClass("notice")&&l.Text=="Acheté : 2 x Eau"),"réponse affichée");
  SetField(sv,"Admin",Call(n.Host,"AdminView",n.Client,true)); SetField(sv,"AdminVersion",5); SetField(sv,"AdminOpen",true); Call(hud,"Tick"); Clic("Objets"); Check(hud.Descendants.OfType<TextEntry>().Count()==10,"prix réglables"); Clic("Vendeurs"); Check(Texte("Placer un vendeur devant moi")!=null&&Texte("Mettre ici")!=null&&Texte("Retirer")!=null,"gestion des vendeurs"); }
 static void U08_marche_noir(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); var g=n.Game_; Label Texte(string t)=>hud.Descendants.OfType<Label>().FirstOrDefault(l=>l.Text==t);
  void Clic(string texte){ var b=Texte(texte); n.AsClient(()=>Call(b,"OnEvent",new PanelEvent("onclick",b))); n.Deliver(); Call(hud,"Tick"); } bool Cache(string t)=>Texte(t).AncestorsAndSelf.Any(p=>p.HasClass("hidden"));
  Call(g,"Give",n.Client,"dirty_money",1); Call(n.Host,"AdminPlaceBlackMarket",n.Client,true); var pnj=((System.Collections.IList)F(g,"Sellers"))[0]; ((Array)F(F(Call(n.Host,"Find",n.Client),"Save"),"Pocket")).SetValue(Json.Deserialize("{\"Id\":\"dirty_money\",\"Label\":\"Argent sale\",\"Count\":2600}",T("UixStack")),0);
  Call(n.Host,"OpenShop",n.Client,pnj,9999.0); n.Deliver(); Call(hud,"Tick"); Check(Texte("Marché noir")!=null&&Cache("Payer par la banque")&&!Cache("Payer en argent sale"),"boutons du marché noir");
  Call(hud,"ChooseOffer","up9_chargeur_long"); Call(hud,"Tick"); Check(!Texte("Payer en argent sale").HasClass("disabled")&&Texte("Payer en liquide").HasClass("disabled"),"argent sale suffisant, liquide non"); Clic("Payer en argent sale");
  Check(hud.Descendants.OfType<Label>().Any(l=>l.HasClass("notice")&&l.Text=="Acheté : Chargeur long UP-9"),"réponse affichée"); SetField(sv,"Admin",Call(n.Host,"AdminView",n.Client,true)); SetField(sv,"AdminVersion",5); SetField(sv,"AdminOpen",true); Call(hud,"Tick"); Clic("Vendeurs"); Check(Texte("Placer un marché noir devant moi")!=null,"gestion dans F7"); }
 static void U06_coffre(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); var g=n.Game_;
  Label Texte(string t)=>hud.Descendants.OfType<Label>().FirstOrDefault(l=>l.Text==t); void Recevoir(){ n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(sv,"AskView")); n.Deliver(); Call(hud,"Tick"); }
  void Gerer(object v,int version){ SetField(sv,"Admin",v); SetField(sv,"AdminVersion",version); SetField(sv,"AdminOpen",true); Call(hud,"Tick"); } void Clic(string t){ var b=Texte(t); Call(b,"OnEvent",new PanelEvent("onclick",b)); Call(hud,"Tick"); }
  var vue=Call(n.Host,"AdminPlaceChest",n.Client,true,""); var coffre=((System.Collections.IList)F(g,"Chests"))[0]; var inv=Call(n.Host,"Find",n.Client); var pain=Activator.CreateInstance(T("UixStack")); T("UixStack").GetProperty("Id").SetValue(pain,"bread"); T("UixStack").GetProperty("Label").SetValue(pain,"Pain"); ((Array)Call(inv,"Slots",1)).SetValue(pain,0);
  Call(n.Host,"OpenChest",n.Client,coffre,9999.0); Recevoir(); var droite=hud.Descendants.First(p=>p.HasClass("right-panel")); Check((bool)F(sv,"MenuOpen")&&!droite.HasClass("hidden")&&droite.Descendants.Count(p=>p.HasClass("slot")&&!p.HasClass("hidden"))==24,"24 cases"); Check(Texte("Coffre personnel")!=null&&Texte("Prendre le sac").HasClass("hidden"),"titre, sans bouton de sac");
  n.AsClient(()=>{ Call(hud,"BeginDrag",1,0); Call(hud,"EndDrag"); Call(hud,"DropOn",3,20); }); n.Deliver(); Call(hud,"Tick"); Check(Call(hud,"At",3,20)!=null&&Call(hud,"At",1,0)==null,"glissé dans le coffre");
  SetField(sv,"MenuOpen",false); n.AsClient(()=>Call(sv,"AskCloseBag")); n.Deliver(); Call(hud,"Tick"); Check(droite.HasClass("hidden"),"refermé");
  Gerer(vue,5); Clic("Coffres"); Check(Texte("Personnel")!=null&&Texte("Retirer")!=null,"gestion"); var id=(string)F(((System.Collections.IList)F(vue,"Chests"))[0],"Id"); Gerer(Call(n.Host,"AdminSetChest",n.Client,true,id,2,"police"),6); Clic("Choisir"); Check(Texte("Policier").HasClass("chosen")&&!Texte("Médecin").HasClass("chosen"),"métiers cochés");
  Gerer(Call(n.Host,"AdminRemoveChest",n.Client,true,id),7); Check(Texte("Remettre ici")!=null&&Texte("Retirer")==null,"retiré, récupérable"); }
 static void U07_jeter_le_sac_porte(){ using var n=new Net(); var sv=n.Service; var hud=(Panel)Activator.CreateInstance(T("UixHudPanel"),sv); n.Peers.Client.Messages.Clear(); n.AsClient(()=>Call(sv,"AskView")); n.Deliver(); SetField(sv,"MenuOpen",true); Call(hud,"Tick");
  var poignee=hud.Descendants.First(p=>p.HasClass("pack-handle")); Check((bool)Get(poignee,"WantsDrag")&&poignee.Descendants.OfType<Label>().Any(l=>l.Text=="Sac de base"),"titre saisissable");
  n.AsClient(()=>{ Call(hud,"BeginDrag",2,-2); Call(hud,"MoveDrag",new Vector2(300,300),0f); Check(hud.Descendants.Any(p=>p.HasClass("drag-ghost")),"sac sous la souris"); Call(hud,"EndDrag"); Call(hud,"DropOn",1,0); }); n.Deliver(); Call(hud,"Tick"); Check(((System.Collections.ICollection)F(n.Game_,"Bags")).Count==0,"lâché sur une case : rien");
  n.AsClient(()=>{ Call(hud,"BeginDrag",2,-2); Call(hud,"EndDrag"); Call(hud,"DropOnGround"); }); n.Deliver(); Call(hud,"Tick"); Check(((System.Collections.ICollection)F(n.Game_,"Bags")).Count==1&&F(F(sv,"View"),"Pack")==null,"jeté au sol"); }
 static void U03_molette_et_chiffres(){ var scene=new Scene(); using var _=scene.Push(); var sv=new GameObject(scene).Components.Create(Game.TypeLibrary.GetType("UixService"),false); SetField(sv,"View",Vue("null,null,"));
  Call(sv,"Scroll",-1); Check((int)F(sv,"Selected")==8,"de la case 1 à la 9"); Call(sv,"Scroll",1); Check((int)F(sv,"Selected")==0,"et retour"); Call(sv,"PressHand",4); Check((int)F(sv,"Selected")==4,"un chiffre choisit aussi une case vide"); }

 public static int Test(string[] args){int nat=0; Fresh(); nat=Natif.Brancher(); Console.WriteLine($"{nat} fonctions natives neutralisées"); int ok=0,bad=0; var src=Read(args);
  void One(string name,Action a){ var fl=Environment.GetEnvironmentVariable("FILTRE"); if(fl!=null&&!fl.Split(",").Any(name.StartsWith)) return; try{ Fresh(); var r=Game.Scripting.LoadFiles(src); if(!r.Success){ Show(r); throw new Exception("chargement"); } a(); ok++; Console.WriteLine("OK    "+name);}catch(Exception e){ bad++; Console.WriteLine("ECHEC "+name+" : "+(e.Message+(Environment.GetEnvironmentVariable("PILE")!=null?"\n"+e:""))); } }
  Fresh(); var first=Game.Scripting.LoadFiles(src); if(!first.Success){ Show(first); return 1; }
  foreach(var m in T("UixTests").GetMethods(BindingFlags.Public|BindingFlags.Static).Where(m=>m.Name.StartsWith("T")&&char.IsDigit(m.Name[1])).OrderBy(m=>m.Name)) One(m.Name,()=>{ if(m.ReturnType==typeof(Task)) Suivre(()=>Call(T("UixTests"),m.Name)); else Call(T("UixTests"),m.Name); });
  foreach(var m in typeof(Banc).GetMethods(All).Where(m=>m.GetParameters().Length==0&&m.Name.Length>3&&"NRSU".Contains(m.Name[0])&&char.IsDigit(m.Name[1])).OrderBy(m=>m.Name)) One(m.Name,()=>{ try{m.Invoke(null,null);}catch(TargetInvocationException e){ System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); } });
  Console.WriteLine($"{ok} réussis, {bad} échoués"); return bad==0?0:1; }
}
