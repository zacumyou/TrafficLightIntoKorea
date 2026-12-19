using System.Collections.Generic;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;
using Overlay = Game.Rendering.OverlayRenderSystem;
using Color = UnityEngine.Color;
namespace TrafficLightIntoKorea {
public partial class FarSignalSystem {
 internal bool CombinedDisplay(Entity prefab){
  if(!EntityManager.HasComponent<TrafficLightData>(prefab))return false;
  int flags=(int)EntityManager.GetComponentData<TrafficLightData>(prefab).m_Type;
  return (flags&3)!=0&&(flags&12)!=0;
 }
 // Resolve the saved anchor by position, never by transient entity index.
 internal Entity WalkAt(Entity owner,Entity source,float3 point,HashSet<Entity> claimed){
  var em=EntityManager;
  if(!em.HasBuffer<Game.Objects.SubObject>(owner)||!em.HasComponent<TrafficLight>(source)||em.GetComponentData<TrafficLight>(source).m_GroupMask0==0)return Entity.Null;
  var vehicleMask=em.GetComponentData<TrafficLight>(source).m_GroupMask0;
  var near=World.GetExistingSystemManaged<ApproachSignalSystem>();
  float best=claimed==null?2.25f:.25f;
  Entity result=Entity.Null;bool tied=false;
  foreach(var slot in em.GetBuffer<Game.Objects.SubObject>(owner,true)){
   var e=slot.m_SubObject;
   if(e==source||!Live(e)||em.HasComponent<Temp>(e)||em.HasComponent<KoreanSignalClone>(e)||em.HasComponent<KoreanRetired>(e)||!em.HasComponent<TrafficLight>(e)||!em.HasComponent<Transform>(e)||!em.HasComponent<PrefabRef>(e))continue;
   var state=em.GetComponentData<TrafficLight>(e);
   if(state.m_GroupMask0!=0||state.m_GroupMask1==0)continue;
   var pos=em.GetComponentData<Transform>(e).m_Position;
   float distance=math.distancesq(point.xz,pos.xz);
   if(distance>best+.0001f||!NearPedestrianMergeRules.ManualCandidate(vehicleMask,state.m_GroupMask0,state.m_GroupMask1,distance,pos.y-point.y,claimed!=null))continue;
   var p=em.GetComponentData<PrefabRef>(e).m_Prefab;
   if(!em.HasComponent<TrafficLightData>(p)||((int)em.GetComponentData<TrafficLightData>(p).m_Type&3)!=0)continue;
   if((claimed?.Contains(e)??false)||(near?.ClaimsPedestrian(e)??false))continue;
   if(_pedestrianEntries.TryGetValue(e,out var holder)&&(!_entries.TryGetValue(source,out var own)||holder!=own))continue;
   if(result!=Entity.Null&&math.abs(distance-best)<.0001f){tied=true;continue;}
   result=e;best=distance;tied=false;
  }
  return tied?Entity.Null:result;
 }
}
public partial class IndividualSignalTool {
 readonly HashSet<int> _overlayRoads=new HashSet<int>();
 void DrawSignalGroups(IndividualSignalLink link,Entity walk,bool preview){
  var em=EntityManager;
  if(!em.HasBuffer<Game.Net.SubLane>(link.Owner)||!em.HasComponent<TrafficLight>(link.Source))return;
  var near=World.GetExistingSystemManaged<ApproachSignalSystem>().DisplayFor(link.Source);
  var display=link.Far&&!preview?World.GetExistingSystemManaged<FarSignalSystem>().DisplayFor(link.Source):near;
  var state=em.GetComponentData<TrafficLight>(em.HasComponent<TrafficLight>(display)?display:link.Source);
  int cars=em.GetComponentData<TrafficLight>(link.Source).m_GroupMask0;
  int people=walk!=Entity.Null?em.GetComponentData<TrafficLight>(walk).m_GroupMask1:state.m_GroupMask1;
  if(preview&&!_canCombine&&!_moveNear)people=0;
  if(!preview&&em.HasComponent<PrefabRef>(display)){
   var shown=em.GetComponentData<PrefabRef>(display).m_Prefab;
   if(em.HasComponent<TrafficLightData>(shown)&&((int)em.GetComponentData<TrafficLightData>(shown).m_Type&12)==0)people=0;
  }
  if(!em.HasComponent<Transform>(link.Source))return;
  var source=em.GetComponentData<Transform>(link.Source);
  int road=-1;
  if(cars!=0)SignalApproach.Try(em,link.Owner,source,out road,out _,_overlayRoads);
  var anchor=walk!=Entity.Null?walk:link.Far&&!preview?display:link.Source;
  var point=em.HasComponent<Transform>(anchor)?em.GetComponentData<Transform>(anchor).m_Position:source.m_Position;
  var overlay=World.GetOrCreateSystemManaged<Overlay>();var buffer=overlay.GetBuffer(out var wait);wait.Complete();
  var blue=new Color(.12f,.71f,1f,.83f);var green=new Color(.19f,1f,.51f,.95f);
  const Overlay.StyleFlags style=Overlay.StyleFlags.Projected;
  if(walk!=Entity.Null)buffer.DrawCircle(green,new Color(.1f,.95f,.35f,.22f),.12f,style,new float2(0,1),em.GetComponentData<Transform>(walk).m_Position,3f);
  foreach(var sub in em.GetBuffer<Game.Net.SubLane>(link.Owner,true)){
   var lane=sub.m_SubLane;
   if(!em.HasComponent<Game.Net.LaneSignal>(lane)||!em.HasComponent<Game.Net.Curve>(lane)||em.HasComponent<Deleted>(lane)||em.HasComponent<Temp>(lane))continue;
   if(em.HasComponent<Game.Net.MasterLane>(lane))continue;
   var geometry=em.GetComponentData<Game.Net.Curve>(lane);
   var curve=geometry.m_Bezier;
   bool ped=em.HasComponent<Game.Net.PedestrianLane>(lane);
   bool dashed=false;
   if(ped){
    int mask=em.GetComponentData<Game.Net.LaneSignal>(lane).m_GroupMask;
    if((people&mask)==0||(em.GetComponentData<Game.Net.PedestrianLane>(lane).m_Flags&Game.Net.PedestrianLaneFlags.Crosswalk)==0)continue;
    if(math.min(math.distancesq(point.xz,curve.a.xz),math.distancesq(point.xz,curve.d.xz))>16f)continue;
   }else{
    if(road<0||!em.HasComponent<Game.Net.CarLane>(lane)||!em.HasComponent<Game.Net.Lane>(lane))continue;
    var path=em.GetComponentData<Game.Net.Lane>(lane);
    if(path.m_StartNode.GetOwnerIndex()!=road||!LaneTopology.ConnectsLiveRoads(_overlayRoads,path))continue;
    var flags=em.GetComponentData<Game.Net.CarLane>(lane).m_Flags;
    var start=math.normalizesafe((curve.b-curve.a).xz);
    var end=math.normalizesafe((curve.d-curve.c).xz);
    if(MovementGeometry.Classify(flags,math.dot(start,end),start.x*end.y-start.y*end.x)==0)continue;
    dashed=(flags&Game.Net.CarLaneFlags.Unsafe)!=0;
   }
   var color=ped?green:dashed?new Color(.08f,.43f,.65f,.38f):blue;
   int steps=dashed?math.clamp((int)math.ceil(geometry.m_Length/2.4f),2,48)*2:12;
   var last=curve.a;
   for(int i=1;i<=steps;i++){
    float t=(float)i/steps,u=1-t;
    var next=u*u*u*curve.a+3*u*u*t*curve.b+3*u*t*t*curve.c+t*t*t*curve.d;
    if(!dashed||(i&1)==1)buffer.DrawLine(color,color,0,style,new Colossal.Mathematics.Line3.Segment(last,next),ped?.55f:.18f,default);
    last=next;
   }
  }
  overlay.AddBufferWriter(default);
 }
}
}
