using System.Collections.Generic;
using Game;using Game.Common;using Game.Objects;using Game.Prefabs;using Game.Tools;
using Unity.Entities;using Unity.Collections;
namespace TrafficLightIntoKorea {
// Runtime opt-in tag; stripped during serialization and restored from the JSON sidecar.
public struct KoreanJunction:IComponentData,Colossal.Serialization.Entities.IEmptySerializable {}
public partial class KoreanJunctionSystem:GameSystemBase {
 private readonly DeferredVisualQueue<Entity> _deferred=new DeferredVisualQueue<Entity>();
 private bool TryFocus(out Unity.Mathematics.float3 focus){var camera=World.GetExistingSystemManaged<Game.Rendering.CameraUpdateSystem>();var controller=camera?.activeCameraController;focus=controller==null?default:(Unity.Mathematics.float3)controller.pivot;return controller!=null&&Unity.Mathematics.math.all(Unity.Mathematics.math.isfinite(focus));}
 private int FocusBand(Entity node,bool valid,Unity.Mathematics.float3 focus)=>BulkVisualRules.Band(valid,Unity.Mathematics.math.distancesq(EntityManager.GetComponentData<Game.Net.Node>(node).m_Position.xz,focus.xz));
 private bool NearFocus(Entity node){bool valid=TryFocus(out var focus);return FocusBand(node,valid,focus)<2;}
 internal void ActivateVisual(Entity node){if(!Selected(EntityManager,node))return;if(_deferred.Remove(node)){_watch.Track(node);Refresh(node);RuntimeDiagnostics.Count("visual.deferredActivated");}}
 private void TickDeferred(){if(_deferred.Count==0||IsRestoring||Mod.Settings==null||!Mod.Settings.Enabled)return;bool valid=TryFocus(out var focus);_deferred.Tick(node=>Selected(EntityManager,node)&&EntityManager.HasComponent<Game.Net.Node>(node),node=>FocusBand(node,valid,focus)<2,node=>{_watch.Track(node);Refresh(node);RuntimeDiagnostics.Count("visual.deferredActivated");});}
 internal static bool VisualSelected(EntityManager em,Entity node)=>Selected(em,node)&&em.HasComponent<Game.Net.TrafficLights>(node)&&!(Active?._deferred.Contains(node)??false);
 internal static int SelectedCount;
 internal static KoreanJunctionSystem Active;
 private static BulkStatus _status;private static int _statusDone,_statusTotal;
 internal static string RestoreStatus => _status==BulkStatus.None?"":string.Format(Locale.Active("TLK.Bulk."+_status),_statusDone,_statusTotal);
 private static void SetStatus(BulkStatus status,int done=0,int total=0){_status=status;_statusDone=done;_statusTotal=total;}
 private readonly SignQueue<KeyValuePair<Entity,bool>> _commands=new SignQueue<KeyValuePair<Entity,bool>>();
 private int _restoreTotal,_restoreDone;
 internal bool BulkUnavailable=>!_ready||IsRestoring||_applyRequested||_apply.Count>0;
 private bool _applyRequested;private int _applyTotal,_applyDone,_applyCount;private readonly SignQueue<Entity> _apply=new SignQueue<Entity>();
 internal static void ApplyAllFromSettings(){if(Active==null||Active.BulkUnavailable)return;if(Mod.Settings==null||!Mod.Settings.Enabled){SetStatus(BulkStatus.Disabled);return;}Active._commands.Clear();Active._creating.Clear();Active._audibleRequests.Clear();Active._applyRequested=true;SetStatus(BulkStatus.Preparing);}
 private bool ApplyBatch(){if(!_applyRequested&&_apply.Count==0)return false;if(_applyRequested){_applyRequested=false;bool focusValid=TryFocus(out var focus);var bands=new[]{new List<Entity>(),new List<Entity>(),new List<Entity>()};using(var nodes=_nativeSignalNodes.ToEntityArray(Allocator.Temp))foreach(var node in nodes)if(EntityManager.GetComponentData<Game.Net.TrafficLights>(node).m_Flags==0)bands[FocusBand(node,focusValid,focus)].Add(node);foreach(var band in bands)foreach(var node in band)_apply.Enqueue(node);_applyTotal=_apply.Count;_applyDone=0;_applyCount=0;RuntimeDiagnostics.Event("Apply all (automatic far disabled; explicit copies retained) targets="+_applyTotal);}
 if(_apply.Count>0){var node=_apply.Dequeue();if(EntityManager.Exists(node)&&!EntityManager.HasComponent<Deleted>(node)&&!EntityManager.HasComponent<Temp>(node)){World.GetExistingSystemManaged<IndividualSignalData>()?.SetBulkNearOnly(node,true);Select(node,true);if(Selected(EntityManager,node))_applyCount++;}_applyDone++;}
 SetStatus(BulkStatus.Applying,_applyDone,_applyTotal);if(_apply.Count==0){SetStatus(_applyTotal==0?BulkStatus.NoTargets:BulkStatus.Applied,_applyCount);RuntimeDiagnostics.Event("Apply all selection complete="+_applyDone+" deferredVisuals="+_deferred.Count);}return true;}
 internal bool IsRestoring=>_restoreRequested||_restore.Count>0;
 internal void RequestSelect(Entity node,bool on){if(BulkUnavailable)return;World.GetExistingSystemManaged<IndividualSignalData>()?.TraceNode(node,on?"toggle-on":"toggle-off");_commands.Enqueue(new KeyValuePair<Entity,bool>(node,on));RuntimeDiagnostics.Event("Junction command "+node+" korean="+on);}
 internal static void RestoreAllFromSettings(){if(Active==null||!Active._ready){SetStatus(BulkStatus.NoCity);return;}Active.RequestRestoreAll();}

 private bool _restoreRequested;private readonly SignQueue<Entity> _restore=new SignQueue<Entity>();
 internal void RequestRestoreAll(){if(BulkUnavailable)return;World.GetExistingSystemManaged<IndividualSignalData>()?.ForgetAllNodes();_newRoadJunctions.Clear();_commands.Clear();_creating.Clear();_audibleRequests.Clear();_restoreRequested=true;SetStatus(BulkStatus.Queued);RuntimeDiagnostics.Event("Restore all requested");}
 private bool RestoreBatch(){if(!IsRestoring)return false;if(_restoreRequested){_restoreRequested=false;_restore.Clear();var owners=new HashSet<Entity>(_nodes);using(var a=_selected.ToEntityArray(Allocator.Temp))foreach(var e in a)owners.Add(e);
 World.GetExistingSystemManaged<ApproachSignalSystem>()?.CollectOwners(owners);World.GetExistingSystemManaged<FarSignalSystem>()?.CollectOwners(owners);World.GetExistingSystemManaged<LeftSignalSystem>()?.CollectOwners(owners);
 if(BetterBulldozerRestore.Available)using(var a=_nativeSignalNodes.ToEntityArray(Allocator.Temp))foreach(var e in a)if(BetterBulldozerRestore.CanRestore(EntityManager,e))owners.Add(e);
 foreach(var e in owners)_restore.Enqueue(e);_restoreTotal=_restore.Count;_restoreDone=0;RuntimeDiagnostics.Event("Restore all targets="+_restoreTotal);}
 int budget=BetterBulldozerRestore.Available?1:16;while(budget-->0&&_restore.Count>0){Select(_restore.Dequeue(),false);_restoreDone++;}
 SetStatus(BulkStatus.Restoring,_restoreDone,_restoreTotal);
 if(_restore.Count==0){_nodes.Clear();_known.Clear();_deferred.Clear();_watch.Clear();_cursor=0;SelectedCount=0;SetStatus(BulkStatus.Restored,_restoreDone);RuntimeDiagnostics.Event("Restore all completed="+_restoreDone);}
 return true;}

 private EntityQuery _sounds;private EntityQuery _nativeSignalNodes;private EntityQuery _selected;private readonly List<Entity> _nodes=new List<Entity>();private readonly HashSet<Entity> _known=new HashSet<Entity>();private int _cursor;private bool _ready,_loaded;private int _version=-1;private readonly JunctionWatch _watch=new JunctionWatch();private float _nextSettings;private string _settings="";
 internal static bool Selected(EntityManager em,Entity e)=>e!=Entity.Null&&em.Exists(e)&&!em.HasComponent<Deleted>(e)&&!em.HasComponent<Temp>(e)&&em.HasComponent<KoreanJunction>(e);
 protected override void OnCreate(){base.OnCreate();Active=this;_sounds=GetEntityQuery(ComponentType.ReadOnly<ToolUXSoundSettingsData>());_nativeSignalNodes=GetEntityQuery(ComponentType.ReadOnly<Game.Net.Node>(),ComponentType.ReadOnly<Game.Net.TrafficLights>(),ComponentType.Exclude<Deleted>(),ComponentType.Exclude<Temp>());_selected=GetEntityQuery(ComponentType.ReadOnly<KoreanJunction>(),ComponentType.Exclude<Deleted>(),ComponentType.Exclude<Temp>());}
 protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose p,GameMode m){_newRoadJunctions.Clear();_commands.Clear();_creating.Clear();_audibleRequests.Clear();CreationFailed=Entity.Null;_nativeRemoved.Clear();_applyRequested=false;_apply.Clear();SetStatus(BulkStatus.None);_restoreRequested=false;_restore.Clear();_ready=_loaded=false;_nodes.Clear();_known.Clear();_deferred.Clear();_watch.Clear();_cursor=0;_version=-1;SelectedCount=0;base.OnGamePreload(p,m);}
 protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose p,GameMode m){base.OnGameLoadingComplete(p,m);_ready=m==GameMode.Game;}
 internal void Select(Entity node,bool on){using(RuntimeDiagnostics.Measure("Junction.Select"))SelectCore(node,on);} private void SelectCore(Entity node,bool on,bool nativeRemoval=false){if(!_ready)return;if(on&&(!EntityManager.Exists(node)||EntityManager.HasComponent<Deleted>(node)||EntityManager.HasComponent<Temp>(node)))return;
  if(on){if(!SignalSelectionRules.CanApply(EntityManager.Exists(node),EntityManager.HasComponent<Game.Net.Node>(node),EntityManager.HasComponent<Game.Net.TrafficLights>(node)))return;if(_restoreRequested||_restore.Count>0)return;bool bulk=World.GetExistingSystemManaged<IndividualSignalData>()?.BulkNearOnly(node)??false;if(!EntityManager.HasComponent<KoreanJunction>(node)){if(bulk&&!NearFocus(node)){_deferred.Add(node);RuntimeDiagnostics.Count("visual.deferredSelected");}EntityManager.AddComponent<KoreanJunction>(node);}if(!bulk)_deferred.Remove(node);Track(node);SelectedCount=_nodes.Count;Refresh(node);}
  else{_deferred.Remove(node);if(!nativeRemoval)World.GetExistingSystemManaged<IndividualSignalData>()?.ForgetNode(node);_watch.Untrack(node);World.GetExistingSystemManaged<DirectionalLightSystem>()?.RemoveOwner(node);if(EntityManager.Exists(node)&&EntityManager.HasComponent<KoreanJunction>(node))EntityManager.RemoveComponent<KoreanJunction>(node);World.GetExistingSystemManaged<LeftSignalSystem>()?.RemoveOwner(node);World.GetExistingSystemManaged<ApproachSignalSystem>()?.RemoveOwner(node);World.GetExistingSystemManaged<FarSignalSystem>()?.RemoveOwner(node);if(_known.Remove(node))_nodes.Remove(node);SelectedCount=_nodes.Count;RestoreOwnerVisuals(node);if(!nativeRemoval){if(!(World.GetExistingSystemManaged<IndividualSignalData>()?.HasRetainedSettings(node)??false))BetterBulldozerRestore.Restore(EntityManager,node);}}
 }
 private void Track(Entity e){if(_known.Add(e))_nodes.Add(e);if(!_deferred.Contains(e))_watch.Track(e);}
 private void Refresh(Entity e){if(!VisualSelected(EntityManager,e))return;World.GetExistingSystemManaged<ApproachSignalSystem>()?.RefreshOwner(e);World.GetExistingSystemManaged<FarSignalSystem>()?.RefreshOwner(e);World.GetExistingSystemManaged<LeftSignalSystem>()?.RefreshOwner(e);World.GetExistingSystemManaged<DirectionalLightSystem>()?.RefreshOwner(e);World.GetExistingSystemManaged<TrafficSignSystem>()?.RefreshOwner(e);}
 internal enum Cue { Select, Place, Move, Remove, Restore, Build, Cancel, Fail }
 internal static void Sound(Cue cue){
  if(Active==null||Active._sounds.CalculateEntityCount()!=1)return;
  var sounds=Active._sounds.GetSingleton<ToolUXSoundSettingsData>();
  Entity clip;
  switch(cue){
   case Cue.Select: clip=sounds.m_SelectEntitySound;break;
   case Cue.Place: clip=sounds.m_PlacePropSound;break;
   case Cue.Move: clip=sounds.m_RelocateBuildingSound;break;
   case Cue.Remove: clip=sounds.m_PropPlantBulldozeSound;break;
   case Cue.Restore: clip=sounds.m_NetCancelSound;break;
   case Cue.Build: clip=sounds.m_NetBuildSound;break;
   case Cue.Cancel: clip=sounds.m_NetCancelSound;break;
   default: clip=sounds.m_PlaceBuildingFailSound;break;
  }
  if(clip!=Entity.Null)Active.World.GetExistingSystemManaged<Game.Audio.AudioManager>()?.PlayUISound(clip);
 }
 protected override void OnDestroy(){if(Active==this)Active=null;base.OnDestroy();}
 protected override void OnUpdate(){if(!_ready)return;if(_nativeRemoved.Count>0){var removed=_nativeRemoved.Dequeue();using(RuntimeDiagnostics.Measure("NativeRemoval.Cleanup"))SelectCore(removed,false,true);}TickSignalCreation();TickDeferred();if(RestoreBatch()||ApplyBatch())return;TickNewRoadJunction();for(int i=0;i<1&&_commands.Count>0;i++){var c=_commands.Dequeue();if(EntityManager.Exists(c.Key)&&!EntityManager.HasComponent<Deleted>(c.Key)&&!EntityManager.HasComponent<Temp>(c.Key)){if(c.Value&&!EntityManager.HasComponent<Game.Net.TrafficLights>(c.Key)){BeginSignalCreation(c.Key,true);continue;}_creating.Remove(c.Key);_audibleRequests.Remove(c.Key);if(c.Value)World.GetExistingSystemManaged<IndividualSignalData>()?.SetBulkNearOnly(c.Key,false);bool changed=Selected(EntityManager,c.Key)!=c.Value;Select(c.Key,c.Value);if(changed&&Selected(EntityManager,c.Key)==c.Value)Sound(c.Value?Cue.Build:Cue.Restore);}}SelectedCount=_nodes.Count;if(!_loaded){using(var a=_selected.ToEntityArray(Allocator.Temp))foreach(var e in a){Track(e);Refresh(e);}_loaded=true;}
  if(_version!=Catalog.Version){_version=Catalog.Version;foreach(var e in _nodes)Refresh(e);}
  if(UnityEngine.Time.realtimeSinceStartup>=_nextSettings&&Mod.Settings!=null){_nextSettings=UnityEngine.Time.realtimeSinceStartup+1;var s=Mod.Settings;string key=s.Enabled+"/"+s.UseStraightLeftAssets+"/"+s.StraightLeftVehicleAsset+"/"+s.StraightLeftCrosswalkAsset+"/"+s.AddFarSignals+"/"+s.HideLeftReplacedLights+"/"+s.FarSidewalkInset;foreach(var name in SourceNames.All)key+="/"+s.Selection(name);if(key!=_settings){_settings=key;foreach(var e in _nodes)Refresh(e);}}
  // One topology watcher fans changes out to every visual system.
  using(RuntimeDiagnostics.Measure("Junction.TopologyWatch"))_watch.Tick(EntityManager,Refresh);
  // Reconcile one selected junction per update, including native signal removal.
  if(_nodes.Count==0)return;if(_cursor>=_nodes.Count)_cursor=0;var node=_nodes[_cursor];if(!Selected(EntityManager,node)){World.GetExistingSystemManaged<ApproachSignalSystem>()?.RemoveOwner(node);World.GetExistingSystemManaged<FarSignalSystem>()?.RemoveOwner(node);World.GetExistingSystemManaged<LeftSignalSystem>()?.RemoveOwner(node);_watch.Untrack(node);World.GetExistingSystemManaged<DirectionalLightSystem>()?.RemoveOwner(node);_known.Remove(node);_nodes[_cursor]=_nodes[_nodes.Count-1];_nodes.RemoveAt(_nodes.Count-1);}else _cursor++;
 }
}
}
