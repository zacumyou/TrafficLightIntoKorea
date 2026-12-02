using Game;using Game.Common;using Game.Objects;using Game.Rendering;using Game.Tools;using Unity.Collections;using Unity.Entities;using Unity.Mathematics;
namespace TrafficLightIntoKorea {
internal struct FarVisibilityRetry:IComponentData {internal float Next;internal int Attempts;}
// Audit both approach and far displays; intentional approach hiding remains intact.
// Far displays also receive persistent override protection without
// depending on Anarchy or modifying native objects/intentional near-side hiding.
public partial class FarVisibilitySystem:GameSystemBase {
 private EntityQuery _blocked,_displays;private bool _ready;private float _next;private int _chunkIndex,_offset;
 private struct AuditItem { internal Entity Display; internal int Chunk,Offset; }
 private readonly AuditItem[] _audit=new AuditItem[64];

 // Copy the small audit window before repairs move entities between chunks.
 private int ReadAuditWindow(){
  using(var chunks=_displays.ToArchetypeChunkArray(Allocator.Temp)){
   if(chunks.Length==0)return 0;
   int chunk=_chunkIndex<chunks.Length?_chunkIndex:0;
   int offset=_offset<chunks[chunk].Count?_offset:0;
   int firstChunk=chunk,firstOffset=offset,count=0;
   var handle=GetEntityTypeHandle();
   do{
    var entities=chunks[chunk].GetNativeArray(handle);
    while(offset<entities.Length){
     var display=entities[offset++];
     _audit[count++]=new AuditItem{Display=display,Chunk=offset==entities.Length?chunk+1:chunk,Offset=offset==entities.Length?0:offset};
     if(count==_audit.Length||(chunk==firstChunk&&offset==firstOffset))return count;
    }
    chunk=(chunk+1)%chunks.Length;
    offset=0;
   }while(chunk!=firstChunk||firstOffset!=0);
   return count;
  }
 }
 protected override void OnCreate(){base.OnCreate();
  _displays=GetEntityQuery(ComponentType.ReadOnly<KoreanSignalClone>(),ComponentType.ReadOnly<IndividualSignalLink>(),ComponentType.ReadOnly<Transform>(),ComponentType.Exclude<Deleted>(),ComponentType.Exclude<KoreanRetired>(),ComponentType.Exclude<Temp>());
  _blocked=GetEntityQuery(new EntityQueryDesc{All=new[]{ComponentType.ReadOnly<FarSignal>(),ComponentType.ReadOnly<KoreanSignalClone>(),ComponentType.ReadOnly<IndividualSignalLink>()},Any=new[]{ComponentType.ReadOnly<Overridden>(),ComponentType.ReadOnly<Hidden>()},None=new[]{ComponentType.Exclude<Deleted>(),ComponentType.Exclude<KoreanRetired>(),ComponentType.Exclude<Temp>()}});
 }
 protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose p,GameMode mode){_ready=false;_next=0;_chunkIndex=_offset=0;base.OnGamePreload(p,mode);}
 protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose p,GameMode mode){base.OnGameLoadingComplete(p,mode);_ready=mode==GameMode.Game;}
 private bool Active(Entity e){var link=EntityManager.GetComponentData<IndividualSignalLink>(e);
  if(!EntityManager.Exists(link.Source)||EntityManager.HasComponent<Deleted>(link.Source)||EntityManager.HasComponent<Temp>(link.Source)||!EntityManager.Exists(link.Owner)||EntityManager.HasComponent<Deleted>(link.Owner)||EntityManager.HasComponent<Temp>(link.Owner)||!KoreanJunctionSystem.VisualSelected(EntityManager,link.Owner))return false;
  if(!link.Far)return RenderRecoveryRules.AuditDisplay(false,EntityManager.HasComponent<Hidden>(e),false,null);
  int? mode=World.GetExistingSystemManaged<IndividualSignalData>()?.Get(link.Owner,link.Source)?.farMode;
  return RenderRecoveryRules.AuditDisplay(true,EntityManager.HasComponent<Hidden>(e),Mod.Settings.AddFarSignals,mode);
 }
 private void Refresh(Entity e){if(!EntityManager.HasComponent<Updated>(e))EntityManager.AddComponent<Updated>(e);if(!EntityManager.HasComponent<BatchesUpdated>(e))EntityManager.AddComponent<BatchesUpdated>(e);}
 protected override void OnUpdate(){using(RuntimeDiagnostics.Measure("FarVisibilitySystem.OnUpdate")){if(!_ready||Mod.Settings==null||!Mod.Settings.Enabled)return;
  if(!_blocked.IsEmptyIgnoreFilter)using(var blocked=_blocked.ToEntityArray(Allocator.Temp))foreach(var e in blocked){if(!Active(e))continue;
   if(EntityManager.HasComponent<Overridden>(e))EntityManager.RemoveComponent<Overridden>(e);
   if(EntityManager.HasComponent<Hidden>(e))PersistentSignalVisibility.Show(EntityManager,e);
   RuntimeDiagnostics.Count("far.visibilityRepair");Refresh(e);RuntimeDiagnostics.Event("Far visibility protection restored "+e);
  }
  float now=UnityEngine.Time.realtimeSinceStartup;if(now<_next)return;_next=now+.5f;
  if(_displays.IsEmptyIgnoreFilter){_chunkIndex=_offset=0;return;}
  var camera=World.GetExistingSystemManaged<CameraUpdateSystem>();if(camera==null||!camera.TryGetLODParameters(out var parameters)||camera.activeViewer==null)return;
  var batches=World.GetExistingSystemManaged<BatchDataSystem>();var rendering=World.GetExistingSystemManaged<RenderingSystem>();if(batches==null||rendering==null)return;
  var lod=RenderingUtils.CalculateLodParameters(batches.GetLevelOfDetail(rendering.frameLod,camera.activeCameraController),parameters);
  {
   int count=ReadAuditWindow(),requested=0;
   for(int i=0;i<count;i++){
    var item=_audit[i];
    _chunkIndex=item.Chunk;
    _offset=item.Offset;
    var e=item.Display;
    bool needsRefresh=false;
    if(EntityManager.HasComponent<CullingInfo>(e)){
     var c=EntityManager.GetComponentData<CullingInfo>(e);
     if(c.m_PassedCulling!=0)continue;
     float distance=RenderingUtils.CalculateMinDistance(c.m_Bounds,parameters.cameraPosition,camera.activeViewer.forward,lod);
     needsRefresh=RenderingUtils.CalculateLod(distance*distance,lod)>c.m_MinLod;
    }else needsRefresh=math.distancesq(EntityManager.GetComponentData<Transform>(e).m_Position,parameters.cameraPosition)<600f*600f;
    if(!needsRefresh)continue;
    var retry=EntityManager.HasComponent<FarVisibilityRetry>(e)?EntityManager.GetComponentData<FarVisibilityRetry>(e):default;
    if(now<retry.Next||!Active(e))continue;
    retry.Next=now+RenderRecoveryRules.RetryDelay(retry.Attempts);retry.Attempts=math.min(retry.Attempts+1,3);
    if(EntityManager.HasComponent<FarVisibilityRetry>(e))EntityManager.SetComponentData(e,retry);else EntityManager.AddComponentData(e,retry);
    requested++;RuntimeDiagnostics.Count("display.cullingRepair");Refresh(e);RuntimeDiagnostics.Event("Signal culled-display recovery requested "+e+" far="+EntityManager.GetComponentData<IndividualSignalLink>(e).Far+" stage="+retry.Attempts);if(requested>=4)break;
   }
  }
 }}
}
}
