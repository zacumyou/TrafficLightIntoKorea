using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Game;using Game.Common;using Game.Objects;using Game.Prefabs;using Game.SceneFlow;using Game.Tools;
using Unity.Entities;using Unity.Collections;using Unity.Mathematics;
namespace TrafficLightIntoKorea {
public partial class IndividualSignalData:GameSystemBase {
 private readonly BulkFarPolicy _bulkFar=new BulkFarPolicy(); internal void SetBulkNearOnly(Entity node,bool value)=>_bulkFar.Set(NodeKey(node),value); internal bool BulkNearOnly(Entity node)=>_bulkFar.NearOnly(NodeKey(node));
 private readonly HashSet<string> _legacyChoiceProbed=new HashSet<string>(StringComparer.Ordinal);
 private readonly Dictionary<string,SignalChoice> _choices=new Dictionary<string,SignalChoice>();
 private readonly List<Entity> _savedNodes=new List<Entity>();private string _loadId,_snapshot,_saveName;private bool _ready,_saving,_readFailed;
 private readonly RestoreNodeState _restoreState=new RestoreNodeState();private HashSet<string> _unresolved=>_restoreState.Pending;
 
 private IncrementalNodeRestore<Entity> _restoreScan;private int _restorePass,_restored,_restoreStartCount,_restoreNodeCount,_stalledPasses;private float _nextRestore;
 private readonly HashSet<string> _retainedNodes=new HashSet<string>(StringComparer.Ordinal);
 internal bool HasRetainedSettings(Entity node){var key=NodeKey(node);return key!=null&&_retainedNodes.Contains(key);}
 internal bool HasForcedFar{get;private set;}
 internal static string SaveStatus="";internal static string SaveProblem="";
 private static string Hash(string text){RuntimeDiagnostics.Count("settings.hash");using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");}
 private static string Point(float3 p)=>string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2}",math.round(p.x*10),math.round(p.y*10),math.round(p.z*10));
 internal string NodeKey(Entity node){if(!EntityManager.Exists(node)||!EntityManager.HasComponent<Game.Net.Node>(node))return null;return "N2:"+Point(EntityManager.GetComponentData<Game.Net.Node>(node).m_Position);}
 internal string LegacyNodeKey(Entity node){
  if(!EntityManager.Exists(node)||!EntityManager.HasComponent<Game.Net.Node>(node)||!EntityManager.HasBuffer<Game.Net.ConnectedEdge>(node))return null;
  var links=new List<string>();foreach(var item in EntityManager.GetBuffer<Game.Net.ConnectedEdge>(node,true)){
   var e=item.m_Edge;if(!EntityManager.Exists(e)||EntityManager.HasComponent<Deleted>(e)||!EntityManager.HasComponent<Game.Net.Edge>(e))continue;
   var edge=EntityManager.GetComponentData<Game.Net.Edge>(e);var other=edge.m_Start==node?edge.m_End:edge.m_Start;
   if(!EntityManager.HasComponent<Game.Net.Node>(other))return null;string name="";
   if(EntityManager.HasComponent<PrefabRef>(e)&&World.GetExistingSystemManaged<PrefabSystem>().TryGetPrefab<PrefabBase>(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab,out var p))name=p.name;
   links.Add(Point(EntityManager.GetComponentData<Game.Net.Node>(other).m_Position)+":"+name);
  }links.Sort(StringComparer.Ordinal);return Hash(Point(EntityManager.GetComponentData<Game.Net.Node>(node).m_Position)+"|"+string.Join("|",links));
 }
 internal string Key(Entity owner,Entity source,bool legacy=false,bool previous=false,float heightOffset=0){var node=legacy?LegacyNodeKey(owner):NodeKey(owner);if(node==null||!EntityManager.Exists(source)||EntityManager.HasComponent<Deleted>(source)||EntityManager.HasComponent<Temp>(source)||!EntityManager.HasComponent<Transform>(source)||!EntityManager.HasComponent<PrefabRef>(source))return null;
  var t=EntityManager.GetComponentData<Transform>(source);var p=EntityManager.GetComponentData<PrefabRef>(source).m_Prefab;if(!World.GetExistingSystemManaged<PrefabSystem>().TryGetPrefab<PrefabBase>(p,out var asset))return null;
  // Refuse indistinguishable overlapping originals rather than applying to both.
  if(EntityManager.HasBuffer<Game.Objects.SubObject>(owner))foreach(var item in EntityManager.GetBuffer<Game.Objects.SubObject>(owner,true)){var e=item.m_SubObject;if(e==source||!EntityManager.Exists(e)||EntityManager.HasComponent<KoreanSignalClone>(e)||!EntityManager.HasComponent<TrafficLight>(e)||!EntityManager.HasComponent<PrefabRef>(e)||!EntityManager.HasComponent<Transform>(e))continue;var o=EntityManager.GetComponentData<Transform>(e);if(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab==p&&((legacy||previous)?math.distancesq(o.m_Position,t.m_Position):math.distancesq(o.m_Position.xz,t.m_Position.xz))<.0025f&&math.abs(math.dot(o.m_Rotation.value,t.m_Rotation.value))>.9999f)return null;}
  var forward=math.rotate(t.m_Rotation,new float3(0,0,1));
  // Native object elevation is recomputed on load (observed 0.5m drift). It is not identity.
  var position=t.m_Position;position.y=legacy||previous?position.y+heightOffset:0;
  return Hash((legacy||previous?"":"S3|")+node+"|"+asset.name+"|"+Point(position)+"|"+Point(forward));
 }
 private bool _hasUnanchoredSaveRecords;
 private readonly Dictionary<string,List<SignalChoice>> _savedSources=new Dictionary<string,List<SignalChoice>>();
 private void RememberSource(SignalChoice c,Entity owner,Entity source){
  var t=EntityManager.GetComponentData<Transform>(source);
  var f=math.rotate(t.m_Rotation,new float3(0,0,1));
  c.sourceNode=NodeKey(owner);c.sourcePose=new[]{t.m_Position.x,t.m_Position.z,f.x,f.z};
 }
 private SignalChoice MatchSource(Entity owner,Entity source,string key){
  var node=NodeKey(owner);var t=EntityManager.GetComponentData<Transform>(source);
  var f=math.rotate(t.m_Rotation,new float3(0,0,1));
  SignalChoice match=null;
  if(node==null||!_savedSources.TryGetValue(node,out var group))return null;
  foreach(var c in group){
   var p=c.sourcePose;
   if(c.sourceNode!=node||p==null||p.Length!=4||math.distancesq(t.m_Position.xz,new float2(p[0],p[1]))>.0625f||math.distancesq(f.xz,new float2(p[2],p[3]))>.0025f)continue;
   if(match!=null)return null;
   match=c;
  }
  if(match==null)return null;
  if(EntityManager.HasBuffer<Game.Objects.SubObject>(owner))foreach(var item in EntityManager.GetBuffer<Game.Objects.SubObject>(owner,true)){
   var e=item.m_SubObject;
   if(e==source||!EntityManager.HasComponent<TrafficLight>(e)||EntityManager.HasComponent<KoreanSignalClone>(e)||!EntityManager.HasComponent<Transform>(e))continue;
   var other=EntityManager.GetComponentData<Transform>(e);
   if(math.distancesq(other.m_Position.xz,new float2(match.sourcePose[0],match.sourcePose[1]))<=.0625f&&math.distancesq(math.rotate(other.m_Rotation,new float3(0,0,1)).xz,f.xz)<.01f)return null;
  }
  _choices.Remove(match.key);match.key=key;_choices[key]=match;return match;
 }
 internal SignalChoice Get(Entity owner,Entity source){
  if(_choices.Count==0)return null;RuntimeDiagnostics.Count("settings.lookup");
  var key=Key(owner,source);if(key==null)return null;if(_choices.TryGetValue(key,out var c)){if(c.sourcePose==null)RememberSource(c,owner,source);return c;}
  // Probe old height-sensitive hashes once per stable identity, never per rendered frame.
  if(!_legacyChoiceProbed.Add(key))return null;var anchored=MatchSource(owner,source,key);if(anchored!=null)return anchored;
  if(!_hasUnanchoredSaveRecords)return null;
  SignalChoice found=null;string foundKey=null;
  var transform=EntityManager.GetComponentData<Transform>(source);
  World.GetExistingSystemManaged<PrefabSystem>().TryGetPrefab<PrefabBase>(EntityManager.GetComponentData<PrefabRef>(source).m_Prefab,out var prefab);
  var nodes=new[]{NodeKey(owner),LegacyNodeKey(owner)};var direction=Point(math.rotate(transform.m_Rotation,new float3(0,0,1)));
  for(int step=-20;step<=20;step++)for(int generation=0;generation<2;generation++){
   if(nodes[generation]==null)continue;var point=transform.m_Position;point.y+=step*.1f;
   var old=Hash(nodes[generation]+"|"+prefab.name+"|"+Point(point)+"|"+direction);
   if(old==null||!_choices.TryGetValue(old,out var candidate))continue;
   if(foundKey!=null&&foundKey!=old){RuntimeDiagnostics.Event("Ambiguous legacy signal identity; settings retained without applying");return null;}
   found=candidate;foundKey=old;
  }
  // Older S3 files have only a hash. Probe adjacent 10 cm cells on the same node and heading.
  if(found==null&&nodes[0]!=null&&prefab!=null){
   var center=transform.m_Position;center.y=0;
   for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++){
    if(x==0&&z==0)continue;
    var old=Hash("S3|"+nodes[0]+"|"+prefab.name+"|"+Point(center+new float3(x*.1f,0,z*.1f))+"|"+direction);
    if(!_choices.TryGetValue(old,out var candidate)||candidate.sourcePose!=null||candidate.manualPosition==null&&candidate.nearMove==null)continue;
    if(found!=null)return null;
    found=candidate;foundKey=old;
   }
   if(found!=null&&EntityManager.HasBuffer<Game.Objects.SubObject>(owner))foreach(var item in EntityManager.GetBuffer<Game.Objects.SubObject>(owner,true)){
    var e=item.m_SubObject;
    if(e!=source&&EntityManager.HasComponent<TrafficLight>(e)&&!EntityManager.HasComponent<KoreanSignalClone>(e)&&EntityManager.HasComponent<Transform>(e)&&math.distancesq(EntityManager.GetComponentData<Transform>(e).m_Position.xz,center.xz)<.1f)return null;
   }
  }
  if(found==null)return null;
  RememberSource(found,owner,source);
  _choices.Remove(foundKey);found.key=key;_choices[key]=found;
  RuntimeDiagnostics.Event("Migrated legacy signal choice to stable identity");return found;
 }
 internal bool Set(Entity owner,Entity source,string action,string asset,bool far){if(!_ready)return false;var key=Key(owner,source);if(key==null)return false;if(!_choices.TryGetValue(key,out var c)){var old=Get(owner,source);c=new SignalChoice{key=key,nearRoadName=old?.nearRoadName??"",farRoadName=old?.farRoadName??"",nearAsset=old?.nearAsset??"",farAsset=old?.farAsset??"",farMode=old?.farMode??-1,nearHidden=old?.nearHidden??false,nearSigns=old?.nearSigns,farSigns=old?.farSigns,nearProps=old?.nearProps,nearOffset=old?.nearOffset??0,nearRotation=old?.nearRotation??0,nearLateral=old?.nearLateral??0,farOffset=old?.farOffset??0,farRotation=old?.farRotation??0,farLateral=old?.farLateral??0,nearMove=old?.nearMove,joinWalk=old?.joinWalk??false,manualPosition=old?.manualPosition,manualRotation=old?.manualRotation,farProps=old?.farProps};}
  if(action=="hideNear"&&!far){if(!(World.GetExistingSystemManaged<FarSignalSystem>()?.DisplayReady(source)??false))return false;c.nearHidden=true;c.farMode=1;}else if(action=="restoreNear"&&far)c.nearHidden=false;else
  if(action=="offset"||action=="rotation"||action=="lateral"){if(!float.TryParse(asset,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var offset)||float.IsNaN(offset)||float.IsInfinity(offset))return false;if(far){if(action=="rotation")c.farRotation=FarOffsetRules.FarRotation(offset);else if(action=="lateral")c.farLateral=FarOffsetRules.Clamp(offset);else c.farOffset=FarOffsetRules.Clamp(offset);}else{if(action=="rotation")c.nearRotation=FarOffsetRules.Rotation(offset);else if(action=="lateral")c.nearLateral=FarOffsetRules.Clamp(offset);else c.nearOffset=FarOffsetRules.Clamp(offset);}RememberSource(c,owner,source);_choices[key]=c;if(far)World.GetExistingSystemManaged<FarSignalSystem>()?.RefreshOwner(owner);else{var approach=World.GetExistingSystemManaged<ApproachSignalSystem>();if(approach!=null&&!approach.RefreshPlacement(owner,source))approach.RefreshOwner(owner);}return true;}
  else if(action=="asset"){if(!AssetAllowed(asset)||!Catalog.Entries.TryGetValue(asset,out var candidate)||!EntityManager.HasComponent<TrafficLightData>(candidate))return false;if(far)c.farAsset=asset;else c.nearAsset=asset;}
  else if(action=="reset"){if(far)c.farAsset="";else c.nearAsset="";}
  else if(action=="add"){if(EntityManager.GetComponentData<TrafficLight>(source).m_GroupMask0==0)return false;c.manualPosition=null;c.manualRotation=null;c.farMode=1;}else if(action=="delete"&&far){c.farMode=0;c.nearHidden=false;}else if(action=="auto"){c.farMode=-1;c.manualPosition=null;c.manualRotation=null;}else return false;
  RememberSource(c,owner,source);_choices[key]=c;HasForcedFar=_choices.Values.Any(x=>x.farMode==1);World.GetExistingSystemManaged<ApproachSignalSystem>()?.RefreshOwner(owner);World.GetExistingSystemManaged<FarSignalSystem>()?.RefreshOwner(owner);return true;
 }
 internal string SignSelection(Entity owner,Entity source,bool far,int kind){var c=Get(owner,source);var list=far?c?.farSigns:c?.nearSigns;return list!=null&&kind>0&&kind<=list.Length?list[kind-1]??"auto":"auto";}
 internal bool SetSign(Entity owner,Entity source,bool far,int kind,string name){if(!_ready||kind<1||kind>3||name!="auto"&&name!="none"&&SignRules.Kind(name)!=kind)return false;var key=Key(owner,source);if(key==null)return false;var c=Get(owner,source);if(c==null)c=new SignalChoice{key=key};else if(c.key!=key)c=new SignalChoice{key=key,nearRoadName=c.nearRoadName,farRoadName=c.farRoadName,nearAsset=c.nearAsset,farAsset=c.farAsset,farMode=c.farMode,nearHidden=c.nearHidden,nearSigns=c.nearSigns,farSigns=c.farSigns,nearProps=c.nearProps,nearOffset=c.nearOffset,nearRotation=c.nearRotation,nearLateral=c.nearLateral,farOffset=c.farOffset,farRotation=c.farRotation,farLateral=c.farLateral,nearMove=c.nearMove,joinWalk=c.joinWalk,manualPosition=c.manualPosition,manualRotation=c.manualRotation,farProps=c.farProps};var old=far?c.farSigns:c.nearSigns;var list=new[]{"auto","auto","auto"};if(old!=null)Array.Copy(old,list,Math.Min(3,old.Length));list[kind-1]=name;if(far)c.farSigns=list;else c.nearSigns=list;RememberSource(c,owner,source);_choices[key]=c;World.GetExistingSystemManaged<TrafficSignSystem>()?.RefreshOwner(owner);RuntimeDiagnostics.Event("Individual sign key="+key+" far="+far+" kind="+kind+" value="+name);return true;}
 internal bool AssetAllowed(string name){
  var settings=Mod.Settings;
  if(settings==null||string.IsNullOrEmpty(name)||!Catalog.Entries.ContainsKey(name)||
     name.StartsWith("NA_")||name.StartsWith("EU_"))return false;
  if(Catalog.Vehicles.Contains(name)&&IndividualAssetRules.KoreanVehicle(name))return true;
  if(name==settings.StraightLeftVehicleAsset||name==settings.StraightLeftCrosswalkAsset)return true;
  foreach(var source in SourceNames.All)if(name==settings.Selection(source))return true;
  return DirectionalTargetNames.Parse(settings.IndividualAssets).Contains(name);
 }
 internal string[] Allowed(){var set=new HashSet<string>(StringComparer.Ordinal);var settings=Mod.Settings;if(settings==null)return new string[0];foreach(var source in SourceNames.All)set.Add(settings.Selection(source));foreach(var extra in DirectionalTargetNames.Parse(settings.IndividualAssets))set.Add(extra);set.Add(settings.StraightLeftVehicleAsset);set.Add(settings.StraightLeftCrosswalkAsset);foreach(var name in Catalog.Vehicles)if(IndividualAssetRules.KoreanVehicle(name))set.Add(name);set.RemoveWhere(x=>string.IsNullOrEmpty(x)||!Catalog.Entries.ContainsKey(x)||x.StartsWith("NA_")||x.StartsWith("EU_"));var result=set.ToArray();Array.Sort(result,StringComparer.Ordinal);return result;}
 internal Entity Target(Entity owner,Entity source,Entity fallback,bool far)=>Target(owner,Get(owner,source),fallback,far);
 internal Entity Target(Entity owner,SignalChoice choice,Entity fallback,bool far){string name=far?choice?.farAsset:choice?.nearAsset;if(string.IsNullOrEmpty(name)||!AssetAllowed(name)||!Catalog.Entries.TryGetValue(name,out var asset)||!EntityManager.HasComponent<TrafficLightData>(asset))return ApplyAccessories(owner,choice,fallback,far);
  // Visual selection does not change the original traffic simulation or its masks.
  var over=World.GetExistingSystemManaged<OverrideSystem>();var proxy=over.RegularProxy(asset);if(proxy==Entity.Null)over.AwaitDisplay(asset,owner);return ApplyAccessories(owner,choice,proxy==Entity.Null?fallback:proxy,far);
 }
 internal float DisplayLift(Entity display,string name){
  float lift=Catalog.Lift(name);
  if(lift==0||display==Entity.Null||!Catalog.Entries.TryGetValue(name,out var expected))return 0;
  return display==expected||World.GetExistingSystemManaged<OverrideSystem>().VisualSource(display)==expected?lift:0;
 }
 protected override void OnCreate(){base.OnCreate();GameManager.instance.onGameSaveLoad+=Saved;}
 protected override void OnDestroy(){GameManager.instance.onGameSaveLoad-=Saved;base.OnDestroy();}
 protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose p,GameMode m){_ready=false;_saving=false;_readFailed=false;_retainedNodes.Clear();_bulkFar.Clear();_restoreState.Clear();_restoreScan=null;_restorePass=0;_restored=0;_stalledPasses=0;SaveStatus="";SaveProblem="";HasForcedFar=false;_choices.Clear();_savedSources.Clear();_hasUnanchoredSaveRecords=false;_legacyChoiceProbed.Clear();_snapshot=null;_savedNodes.Clear();_loadId=null;base.OnGamePreload(p,m);}
 protected override void OnGameLoaded(Colossal.Serialization.Entities.Context context){base.OnGameLoaded(context);_loadId=context.instigatorGuid.ToString();RuntimeDiagnostics.Event("Individual sidecar load ID="+_loadId);}
 private static string Folder=>Path.Combine(UnityEngine.Application.persistentDataPath,"ModsData","TrafficLightIntoKorea","IndividualSignals");
 private static string FileFor(string id){if(string.IsNullOrEmpty(id)||id.Any(c=>!Uri.IsHexDigit(c)&&c!='-'))throw new InvalidDataException("Invalid save identifier");return Path.Combine(Folder,id+".json");}
 protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose p,GameMode m){base.OnGameLoadingComplete(p,m);_ready=m==GameMode.Game;if(!_ready||string.IsNullOrEmpty(_loadId))return;RuntimeDiagnostics.Event("Settings at save load: enabled="+(Mod.Settings?.Enabled??false)+" id="+_loadId);
  try{var file=FileFor(_loadId);var data=SidecarStorage.Read(file,out var recovered);if(data==null){SaveStatus=Locale.Active("TLK.Save.NoFile");RuntimeDiagnostics.Event("Individual sidecar missing: "+file+"; local/cloud transfer requires matching JSON");return;}if(recovered){SaveStatus=Locale.Active("TLK.Save.Recovered");RuntimeDiagnostics.Event("Individual sidecar recovered from backup: "+file);}
   // Older Unity JSON files omit empty arrays. An absent signals array is valid.
   foreach(var c in data.signals??new SignalChoice[0])if(c!=null&&!string.IsNullOrEmpty(c.key)&&c.farMode>=-1&&c.farMode<=1)_choices[c.key]=c;
   _hasUnanchoredSaveRecords=_choices.Values.Any(record=>record.sourcePose==null||string.IsNullOrEmpty(record.sourceNode));
   foreach(var saved in _choices.Values)if(!string.IsNullOrEmpty(saved.sourceNode)){
    if(!_savedSources.TryGetValue(saved.sourceNode,out var group))_savedSources[saved.sourceNode]=group=new List<SignalChoice>();
    group.Add(saved);
   }
   foreach(var key in data.retainedNodes??new string[0])if(!string.IsNullOrEmpty(key))_retainedNodes.Add(key);
   _restoreState.Load(data.nodes,data.dormantNodes);_bulkFar.Load(data.nearOnlyNodes);
   HasForcedFar=_choices.Values.Any(x=>x.farMode==1);_restorePass=0;_restored=0;_stalledPasses=0;_nextRestore=0;
   RuntimeDiagnostics.Event("Individual sidecar read nodes="+_unresolved.Count+" dormant="+_restoreState.Dormant.Count+" choices="+_choices.Count);
  }catch(Exception e){_readFailed=true;SaveStatus="개별 설정 파일을 불러오지 못했습니다: "+e.Message;SaveProblem=SaveStatus;RuntimeDiagnostics.Event(SaveStatus);}
 }
 internal void TraceNode(Entity node,string action){RuntimeDiagnostics.Event("Individual "+action+" node="+node+" key="+NodeKey(node));}
 internal void ForgetAllNodes(){_bulkFar.Clear();_retainedNodes.UnionWith(_unresolved);_retainedNodes.UnionWith(_restoreState.Dormant);_restoreState.Clear();_restoreScan=null;_restorePass=RestorePassLimit;}
 internal void ForgetNode(Entity node){SetBulkNearOnly(node,false);var key=NodeKey(node);if(key!=null){if(EntityManager.HasComponent<KoreanJunction>(node)||_unresolved.Contains(key))_retainedNodes.Add(key);_restoreState.Forget(key);}var legacy=LegacyNodeKey(node);if(legacy!=null)_restoreState.Forget(legacy);}
 private const int RestorePassLimit=25;
 private string RestoreKey(Entity node){if(!EntityManager.Exists(node)||EntityManager.HasComponent<Deleted>(node)||EntityManager.HasComponent<Temp>(node))return null;RuntimeDiagnostics.Count("restore.nodeKey");return NodeKey(node);}
 private bool RestoreNode(Entity node,string key,string legacy){
  _restoreState.Matched(key);_restoreState.Matched(legacy);
  using(RuntimeDiagnostics.Measure("Individual.RestoreSelect"))World.GetExistingSystemManaged<KoreanJunctionSystem>()?.Select(node,true);
  if(!EntityManager.HasComponent<KoreanJunction>(node))return false;
  _restored++;RuntimeDiagnostics.Event("Individual restored node="+node+" key="+key+(legacy==null?"":" legacy="+legacy));return true;
 }
 private void RestoreTick(){if(!_ready||_saving||_unresolved.Count==0||_restorePass>=RestorePassLimit)return;
  if(_restoreScan==null){
   if(UnityEngine.Time.realtimeSinceStartup<_nextRestore)return;
   Entity[] snapshot;
   using(RuntimeDiagnostics.Measure("Individual.RestoreSnapshot"))
   using(var q=EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Game.Net.Node>(),ComponentType.ReadOnly<Game.Net.ConnectedEdge>(),ComponentType.Exclude<Deleted>(),ComponentType.Exclude<Temp>()))
   using(var nodes=q.ToEntityArray(Allocator.Temp))snapshot=nodes.ToArray();
   _restoreStartCount=_unresolved.Count;_restoreNodeCount=snapshot.Length;
   // Snapshot the view's ground pivot once per pass, not the elevated camera
   // position. No per-frame sorting or camera-dependent object lifetime.
   Func<Entity,int> priority=null;
   var camera=World.GetExistingSystemManaged<Game.Rendering.CameraUpdateSystem>();
   var controller=camera?.activeCameraController;
   if(controller!=null){float3 focus=controller.pivot;if(math.all(math.isfinite(focus))){
    priority=node=>EntityManager.Exists(node)&&EntityManager.HasComponent<Game.Net.Node>(node)?RestoreDistancePriority.Band(math.distancesq(EntityManager.GetComponentData<Game.Net.Node>(node).m_Position.xz,focus.xz)):2;
    RuntimeDiagnostics.Event("Restore camera priority focus="+focus+" bands=600/1800m");
   }}
   if(priority==null)RuntimeDiagnostics.Event("Restore camera unavailable; retaining original order");
   _restoreScan=new IncrementalNodeRestore<Entity>(snapshot,_unresolved,RestoreKey,LegacyNodeKey,RestoreNode,priority);
  }
  _restoreScan.Step(64,.5);
  if(_restoreScan.Done){_restoreState.CompletePass(_restoreNodeCount);_restoreScan=null;_restorePass++;_stalledPasses=_unresolved.Count<_restoreStartCount?0:_stalledPasses+1;_nextRestore=UnityEngine.Time.realtimeSinceStartup+IncrementalNodeRestore<Entity>.RetryDelay(_stalledPasses);SaveStatus=string.Format(Locale.Active("TLK.Save.Restored"),_restored,_unresolved.Count,_restoreState.Dormant.Count);RuntimeDiagnostics.Event("Individual restore pass="+_restorePass+" restored="+_restored+" unresolved="+_unresolved.Count+" dormant="+_restoreState.Dormant.Count);}
 }
 internal void BeforeSave(){if(!_ready||_saving)return;RuntimeDiagnostics.Event("Settings at save: enabled="+(Mod.Settings?.Enabled??false));_saving=true;_savedNodes.Clear();var keys=new HashSet<string>(_unresolved,StringComparer.Ordinal);using(var q=EntityManager.CreateEntityQuery(ComponentType.ReadOnly<KoreanJunction>(),ComponentType.Exclude<Deleted>(),ComponentType.Exclude<Temp>()))using(var nodes=q.ToEntityArray(Allocator.Temp))foreach(var n in nodes){_savedNodes.Add(n);var key=NodeKey(n);if(key!=null){keys.Add(key);RuntimeDiagnostics.Event("Individual save node="+n+" key="+key);}}
  _snapshot=_readFailed?null:Newtonsoft.Json.JsonConvert.SerializeObject(new SignalSidecar{saveName=_saveName,nearOnlyNodes=_bulkFar.Save(keys),retainedNodes=_retainedNodes.ToArray(),nodes=_restoreState.ActiveForSave(keys),dormantNodes=_restoreState.DormantForSave(keys),signals=_choices.Values.ToArray()},Newtonsoft.Json.Formatting.Indented);
  // Strip even the legacy serializable junction tag. Native save contains no dependency on this tag.
  foreach(var n in _savedNodes)EntityManager.RemoveComponent<KoreanJunction>(n);
 }
 internal void AfterSave(){World.GetExistingSystemManaged<PersistentSignalVisibilitySystem>()?.AfterSave();_saving=false;foreach(var n in _savedNodes)if(EntityManager.Exists(n)&&!EntityManager.HasComponent<Deleted>(n)&&!EntityManager.HasComponent<KoreanJunction>(n))EntityManager.AddComponent<KoreanJunction>(n);_savedNodes.Clear();}
 private void Saved(string name,string preview,bool start,bool success){
  if(start){_snapshot=null;_saveName=name;return;}AfterSave();
  if(!success){_snapshot=null;RuntimeDiagnostics.Event("Native save failed; sidecar not committed");return;}
  if(_readFailed){SaveProblem=Locale.Active("TLK.Save.Blocked");RuntimeDiagnostics.Event(SaveProblem);return;}
  if(_snapshot==null){SaveProblem=Locale.Active("TLK.Save.Snapshot");RuntimeDiagnostics.Event(SaveProblem);return;}
  try{var metadata=GameManager.instance.settings.userState.lastSaveGameMetadata;if(metadata==null)throw new InvalidOperationException("Save metadata missing");
   var file=FileFor(metadata.id.guid.ToString());SidecarStorage.Write(file,_snapshot);
   // Normal loading uses metadata ID; direct-data loading uses SaveGameData ID.
   var data=metadata.target?.saveGameData;if(data!=null){var dataFile=FileFor(data.id.guid.ToString());if(!string.Equals(file,dataFile,StringComparison.OrdinalIgnoreCase))SidecarStorage.Write(dataFile,_snapshot);}
   _snapshot=null;SaveProblem="";SaveStatus="개별 설정 저장 완료";RuntimeDiagnostics.Event("Individual signal sidecar saved "+file);
  }catch(Exception e){SaveStatus=string.Format(Locale.Active("TLK.Save.WriteError"),e.Message);SaveProblem=SaveStatus;RuntimeDiagnostics.Event(SaveStatus);}
 }
 protected override void OnUpdate(){using(RuntimeDiagnostics.Measure("Individual.RestoreTick"))RestoreTick();}
}
}
