using Sandbox.UI;
using System.Reflection; using System.Runtime.Loader;
using Sandbox; using Sandbox.Engine; using Sandbox.Internal;
var managed = Environment.GetEnvironmentVariable("SBOX_ENGINE")+"/game/bin/managed"; var dxrp = Environment.GetEnvironmentVariable("DXRP_DLL");
AssemblyLoadContext.Default.Resolving += (c,n)=>{ if(n.Name=="package.dxura.rp") return c.LoadFromAssemblyPath(dxrp); var p=Path.Combine(managed,n.Name+".dll"); return File.Exists(p)?c.LoadFromAssemblyPath(p):null; };
if(args[0]=="test") return Banc.Test(args[1..]);
if(args[0]=="snippets") return Banc.Snippets(args[1]);
return Banc.Run(args);
static partial class Banc {
 public static MemoryFileSystem Data, Mount;
 static Assembly Dxrp;
 public static GlobalContext Fresh(){
  ThreadSafe.MarkMainThread();
  Dxrp ??= AssemblyLoadContext.Default.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("DXRP_DLL"));
  var lib=new TypeLibrary(); lib.AddIntrinsicTypes();
  foreach(var a in new[]{typeof(Vector3).Assembly,typeof(Component).Assembly,typeof(TypeLibrary).Assembly}.Distinct()) lib.AddAssembly(a,false);
  lib.AddAssembly(Dxrp,true);
  var ctx=new GlobalContext{TypeLibrary=lib,FileMount=Mount=new MemoryFileSystem(),FileData=Data=new MemoryFileSystem(),UISystem=new UISystem()}; GlobalContext.Game=ctx; GlobalContext.Current=ctx; Json.Initialize();
  var pl=new PackageLoader("Banc",typeof(Banc).Assembly); pl.OnAfterHotload=()=>ctx.OnHotload(); ctx.ReplaceScriptAssembly=pl.ReplaceScriptAssembly;
  return ctx; }
 const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static object Get(object o,string n){ for(var t=o.GetType();t!=null;t=t.BaseType){ var p=t.GetProperty(n,All|BindingFlags.DeclaredOnly); if(p!=null) return p.GetValue(o); var f=t.GetField(n,All|BindingFlags.DeclaredOnly); if(f!=null) return f.GetValue(o);} throw new Exception("membre Breen introuvable "+o.GetType()+"."+n); }
 // Breen ne compile un corps qu'au premier appel : on force la compilation de TOUTES les methodes, sans les executer.
 public static (int ok,int bad) Bodies(){ int ok=0,bad=0; var mod=Get(Game.Scripting,"Module"); var imgs=(Array)mod.GetType().GetMethod("Images",All).Invoke(mod,null);
  foreach(var host in imgs){ var dm=Get(Get(Get(host,"StartupProgram"),"ScriptCode"),"DeferredMethods"); if(dm==null) continue;
   var ms=new List<object>(); foreach(var c in (Array)Get(Get(Get(host,"StartupProgram"),"ScriptCode"),"ScriptClasses")) foreach(var n in new[]{"DeclaredMethods"}) { foreach(var m in (System.Collections.IEnumerable)Get(c,n)) ms.Add(m); }
   foreach(var m in ((Array)Get(dm,"methods")).Cast<object>().Concat(ms).Distinct().ToArray()) if(m!=null) try{ dm.GetType().GetMethod("PrepareBody",All).Invoke(dm,new[]{m}); ok++; }catch(TargetInvocationException e){ bad++; var x=e.InnerException; object fr=null; try{ var d=typeof(Breen.Script).Assembly.GetType("Breen.ScriptStackTrace").GetMethod("GetFrames",All).Invoke(null,new object[]{x}); fr=((System.Collections.IEnumerable)d)?.Cast<object>().FirstOrDefault(); }catch{} Console.WriteLine("    CORPS "+Get(Get(m,"Owner"),"Type")+"."+Get(m,"Name")+" : "+x.Message+(fr==null?"":"  @ "+Get(fr,"FilePath")+"("+Get(fr,"Line")+")")); } }
  return (ok,bad); }
 static void Show(ScriptSystem.FileLoadResult r){ foreach(var d in r.Diagnostics??[]) Console.WriteLine("    ["+d.Code+"] "+d); }
 public static int Snippets(string path){
  foreach(var block in File.ReadAllText(path).Split("\n---\n")){ var s=block.Trim(); if(s=="")continue; Fresh();
   var r=Game.Scripting.LoadFiles(new Dictionary<string,string>{["x.csx"]=s}); var b=r.Success?Bodies():(0,0); Console.WriteLine((r.Success&&b.Item2==0?"OK    ":"REFUS ")+b.Item1+" corps "+s.Replace("\n"," ")[..Math.Min(150,s.Length)]); Show(r);} return 0; }
 static Dictionary<string,string> Read(string[] args){ var files=new Dictionary<string,string>();
  foreach(var a in args) foreach(var f in Directory.Exists(a)?Directory.GetFiles(a,"*.cs*",SearchOption.AllDirectories):new[]{a}) if((f.EndsWith(".cs")||f.EndsWith(".csx"))&&!f.Contains("/obj/")) files["scripts/"+Path.GetFileNameWithoutExtension(f)+".csx"]=File.ReadAllText(f).TrimStart('\uFEFF');
  return files; }
 public static int Run(string[] args){ Fresh(); var files=Read(args); var r=Game.Scripting.LoadFiles(files); Console.WriteLine($"{files.Count} fichiers, Success={r.Success} Published={r.Published}"); Show(r); if(!r.Success) return 1; var b=Bodies(); Console.WriteLine($"Corps de methodes compiles : {b.ok}, en erreur : {b.bad}"); return b.bad==0?0:1; }}
