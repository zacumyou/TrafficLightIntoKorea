using static TrafficLightIntoKorea.KoreanJunctionSystem;
using Game.Common;using Game.Objects;using Game.Prefabs;using Game.Tools;using Unity.Entities;using Unity.Jobs;using Unity.Mathematics;
namespace TrafficLightIntoKorea {
internal static class ManualSignalPlacement {
 internal const float Radius=FarOffsetRules.Radius;
 internal static bool Valid(float3 origin,float3 point)=>FarOffsetRules.CanPlace(point.x-origin.x,point.y-origin.y,point.z-origin.z);
 internal static float3 Bound(float3 origin,float3 point){var delta=point.xz-origin.xz;float distance=math.length(delta);if(distance>Radius)point.xz=origin.xz+delta*(Radius/distance);return point;}
}
public partial class IndividualSignalData {
 internal bool MoveNear(IndividualSignalLink link,float3 point,string asset){
  if(!_ready||!KoreanJunctionSystem.Selected(EntityManager,link.Owner))return false;
  var source=link.Source;var owner=link.Owner;
  var system=World.GetExistingSystemManaged<ApproachSignalSystem>();
  var display=system.DisplayFor(source);var key=Key(owner,source);
  if(key==null||!EntityManager.HasComponent<Transform>(display)||!ManualSignalPlacement.Valid(EntityManager.GetComponentData<Transform>(source).m_Position,point))return false;
  var c=Get(owner,source)??new SignalChoice();c.key=key;
  var delta=point-EntityManager.GetComponentData<Transform>(display).m_Position;
  delta.y+=Catalog.Lift(asset);
  if(c.nearMove!=null&&c.nearMove.Length==3)delta+=new float3(c.nearMove[0],c.nearMove[1],c.nearMove[2]);
  if(!math.all(math.isfinite(delta)))return false;
  c.nearMove=new[]{delta.x,delta.y,delta.z};RememberSource(c,owner,source);_choices[key]=c;
  system.RefreshOwner(owner);return true;
 }
 internal bool PlaceManual(Entity owner,Entity source,float3 position,quaternion rotation,string asset,bool joinWalk=false){
  if(!_ready||!KoreanJunctionSystem.Selected(EntityManager,owner)||!EntityManager.HasComponent<Transform>(source)||!ManualSignalPlacement.Valid(EntityManager.GetComponentData<Transform>(source).m_Position,position)||!AssetAllowed(asset))return false;
  var key=Key(owner,source);if(key==null)return false;var c=Get(owner,source)??new SignalChoice();c.key=key;c.farMode=1;c.joinWalk=joinWalk;c.manualPosition=new[]{position.x,position.y,position.z};c.manualRotation=new[]{rotation.value.x,rotation.value.y,rotation.value.z,rotation.value.w};c.farAsset=asset;c.farOffset=c.farLateral=c.farRotation=0;
  RememberSource(c,owner,source);_choices[key]=c;HasForcedFar=true;World.GetExistingSystemManaged<FarSignalSystem>().RefreshOwner(owner);return true;
 }
}
public partial class FarSignalSystem {
 private bool TryManualPlan(Entity owner,Entity source,SignalChoice choice,System.Collections.Generic.HashSet<Entity> claimed,out Plan plan){
  plan=null;var p=choice.manualPosition;var q=choice.manualRotation;if(p==null||p.Length!=3||q==null||q.Length!=4)return false;
  var origin=EntityManager.GetComponentData<Transform>(source).m_Position;var position=new float3(p[0],p[1],p[2]);var rotation=new quaternion(q[0],q[1],q[2],q[3]);if(!ManualSignalPlacement.Valid(origin,position)||!math.all(math.isfinite(rotation.value))||math.lengthsq(rotation.value)<.5f)return false;
  rotation=math.normalize(rotation);var axis=-math.rotate(rotation,new float3(0,0,1));position+=axis*FarOffsetRules.Clamp(choice.farOffset)+new float3(axis.z,0,-axis.x)*FarOffsetRules.Clamp(choice.farLateral);position=ManualSignalPlacement.Bound(origin,position);
  var data=World.GetExistingSystemManaged<IndividualSignalData>();var fallback=World.GetExistingSystemManaged<ApproachSignalSystem>().VehicleTarget(source);var prefab=data.Target(owner,source,fallback,true);if(prefab==Entity.Null||!EntityManager.HasComponent<ObjectData>(prefab))return false;
  Entity walk=Entity.Null;
  if(choice.joinWalk&&CombinedDisplay(prefab))walk=WalkAt(owner,source,new float3(p[0],p[1],p[2]),claimed);
  position.y+=data.DisplayLift(prefab,choice.farAsset);plan=new Plan{Manual=true,Pedestrian=walk,Source=source,Prefab=prefab,Transform=new Transform{m_Position=position,m_Rotation=math.mul(quaternion.RotateY(math.radians(FarOffsetRules.FarRotation(choice.farRotation))),rotation)}};return true;
 }
}
public partial class IndividualSignalTool {
 private bool _moveAction;private bool _placing,_moveNear,_canCombine;private IndividualSignalLink _placementLink;private string _placementAsset;private quaternion _placementRotation;
 internal void BeginPlacement(IndividualSignalLink link,Entity prefab,string asset,bool move=false){
  CancelPlacement();if(!EntityManager.Exists(link.Source)||!EntityManager.HasComponent<ObjectData>(prefab))return;
  var far=World.GetExistingSystemManaged<FarSignalSystem>();
  _moveNear=move&&!link.Far;_canCombine=!_moveNear&&far.CombinedDisplay(prefab);
  var display=link.Far?far.DisplayFor(link.Source):World.GetExistingSystemManaged<ApproachSignalSystem>().DisplayFor(link.Source);if(!EntityManager.HasComponent<Transform>(display))return;
  Hover(Entity.Null);_moveAction=move;_placementLink=link;_placementAsset=asset;_placementRotation=EntityManager.GetComponentData<Transform>(display).m_Rotation;
  World.GetOrCreateSystemManaged<ManualSignalPreviewSystem>().Begin(link.Owner,link.Source,prefab,_placementRotation);_placing=true;InitializeRaycast();
 }
 internal void CancelPlacement(){World.GetExistingSystemManaged<ManualSignalPreviewSystem>()?.Cancel();_placing=false;InitializeRaycast();}
 private JobHandle PlacementTick(JobHandle deps){
  if(cancelAction.WasPressedThisFrame()){Sound(Cue.Cancel);CancelPlacement();return deps;}
  if(!EntityManager.Exists(_placementLink.Source)||EntityManager.HasComponent<Deleted>(_placementLink.Source)||!KoreanJunctionSystem.Selected(EntityManager,_placementLink.Owner)){CancelPlacement();return deps;}
  var origin=EntityManager.GetComponentData<Transform>(_placementLink.Source).m_Position;bool hitFound=GetRaycastResult(out Entity owner,out RaycastHit hit);var point=hit.m_HitPosition;bool valid=hitFound&&ManualSignalPlacement.Valid(origin,point);
  var far=World.GetExistingSystemManaged<FarSignalSystem>();
  var walk=valid&&_canCombine?far.WalkAt(_placementLink.Owner,_placementLink.Source,point,null):Entity.Null;
  if(walk!=Entity.Null){
   point=EntityManager.GetComponentData<Transform>(walk).m_Position;
   valid=ManualSignalPlacement.Valid(origin,point);
   if(!valid)walk=Entity.Null;
  }
  DrawSignalGroups(_placementLink,walk,true);
  var overlay=World.GetOrCreateSystemManaged<Game.Rendering.OverlayRenderSystem>();var buffer=overlay.GetBuffer(out var dependency);dependency.Complete();var color=valid?new UnityEngine.Color(.2f,.75f,1f,.5f):new UnityEngine.Color(1f,.3f,.25f,.5f);
  for(int i=0;i<96;i++){float a=i*math.PI*2/96,b=(i+.55f)*math.PI*2/96;var p=origin+new float3(math.cos(a)*ManualSignalPlacement.Radius,.15f,math.sin(a)*ManualSignalPlacement.Radius);var q=origin+new float3(math.cos(b)*ManualSignalPlacement.Radius,.15f,math.sin(b)*ManualSignalPlacement.Radius);buffer.DrawLine(color,new Colossal.Mathematics.Line3.Segment(p,q),.15f);}overlay.AddBufferWriter(default);
  World.GetExistingSystemManaged<ManualSignalPreviewSystem>()?.Move(point+new float3(0,Catalog.Lift(_placementAsset),0),valid);
  if(applyAction.WasPressedThisFrame()){
   if(!valid){Sound(Cue.Fail);return deps;}
   var data=World.GetExistingSystemManaged<IndividualSignalData>();
   if(_moveNear?data.MoveNear(_placementLink,point,_placementAsset):data.PlaceManual(_placementLink.Owner,_placementLink.Source,point,_placementRotation,_placementAsset,walk!=Entity.Null)){Sound(_moveAction?Cue.Move:Cue.Place);CancelPlacement();}else Sound(Cue.Fail);
  }return deps;
 }
}
}
