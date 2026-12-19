using static TrafficLightIntoKorea.KoreanJunctionSystem;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Transform = Game.Objects.Transform;

namespace TrafficLightIntoKorea {
public sealed class AmberToolPrefab : PrefabBase {}

// Native props retain their PrefabRef/Transform in the save. This component records
// the editing pivot and the two specific attachment entities owned by this tool.
public struct AmberPlacement : IComponentData, ISerializable {
 public float3 Pivot, Offset;
 public float Angle;
 public int Asset, Road;
 public Entity Box, Sign;
 public void Serialize<T>(T w) where T:IWriter {
  w.Write(Pivot); w.Write(Offset); w.Write(Angle); w.Write(Asset); w.Write(Road); w.Write(Box); w.Write(Sign);
 }
 public void Deserialize<T>(T r) where T:IReader {
  r.Read(out Pivot); r.Read(out Offset); r.Read(out Angle); r.Read(out Asset); r.Read(out Road); r.Read(out Box); r.Read(out Sign);
 }
}
// Stored separately to keep the original placement save layout readable.
public struct AmberOptions : IComponentData, ISerializable {
 public int Hidden;
 public int3 Signs; // zero uses the prefab, -1 hides, positive selects a SignRules entry
 public void Serialize<T>(T w) where T:IWriter {w.Write(Hidden);w.Write(Signs.x);w.Write(Signs.y);w.Write(Signs.z);}
 public void Deserialize<T>(T r) where T:IReader {r.Read(out Hidden);r.Read(out Signs.x);r.Read(out Signs.y);r.Read(out Signs.z);}
}
public struct AmberAttachment : IComponentData, ISerializable {
 public Entity Parent;
 public void Serialize<T>(T w) where T:IWriter => w.Write(Parent);
 public void Deserialize<T>(T r) where T:IReader => r.Read(out Parent);
}
// Old placements used independent props. Convert them once, including saves
// opened without activating the placement tool.
public partial class AmberMigrationSystem : GameSystemBase {
 EntityQuery _legacy;
 protected override void OnCreate(){
  base.OnCreate();
  _legacy=GetEntityQuery(new EntityQueryDesc{All=new[]{ComponentType.ReadOnly<AmberPlacement>()},None=new[]{ComponentType.ReadOnly<AmberOptions>(),ComponentType.ReadOnly<Deleted>()}});
  RequireForUpdate(_legacy);
 }
 protected override void OnUpdate(){
  var tool=World.GetOrCreateSystemManaged<AmberTool>();
  using(var roots=_legacy.ToEntityArray(Unity.Collections.Allocator.Temp))
   foreach(var root in roots)tool.Migrate(root);
 }
}
// The native SubObjectSystem can recreate the prefab defaults in Modification2B.
public partial class AmberAttachmentSystem : GameSystemBase {
 EntityQuery _changed;
 protected override void OnCreate(){
  base.OnCreate();
  _changed=GetEntityQuery(ComponentType.ReadOnly<AmberOptions>(),ComponentType.ReadOnly<AmberPlacement>(),
   ComponentType.ReadOnly<PrefabRef>(),ComponentType.ReadOnly<Transform>(),ComponentType.ReadOnly<Updated>(),
   ComponentType.Exclude<Deleted>(),ComponentType.Exclude<Temp>());
  RequireForUpdate(_changed);
 }
 protected override void OnUpdate(){
  var tool=World.GetExistingSystemManaged<AmberTool>();
  using(var roots=_changed.ToEntityArray(Unity.Collections.Allocator.Temp))
   foreach(var root in roots)tool.ApplySlots(root);
 }
}
public partial class AmberRemovalSystem : GameSystemBase {
 EntityQuery _removed;
 protected override void OnCreate(){
  base.OnCreate();_removed=GetEntityQuery(ComponentType.ReadOnly<Deleted>(),ComponentType.ReadOnly<AmberPlacement>());RequireForUpdate(_removed);
 }
 protected override void OnUpdate(){
  using(var entries=_removed.ToComponentDataArray<AmberPlacement>(Unity.Collections.Allocator.Temp)){
   foreach(var entry in entries){Retire(entry.Box);Retire(entry.Sign);}
  }
 }
 void Retire(Entity e){if(EntityManager.Exists(e)&&EntityManager.HasComponent<AmberAttachment>(e)&&!EntityManager.HasComponent<Deleted>(e))EntityManager.AddComponent<Deleted>(e);}
}
public partial class AmberTool : ToolBaseSystem {
 internal static readonly string[] Assets={"CSKR3w1lAmberWarningAlternate01","CSKR2w2lAmberWarningAlternate01","CSKR3w1lAmberWarningCenter01",
  // Append only. Saved cities persist the array index.
  "CSKR2w1lSSAmberWarningAlternate01",
  "CSKR3w1lSSAmberWarningAlternate01",
  "CSKR3w1lSSAmberWarningCenter01",
  "CSKRTL2w1lAmberAlternateHeadOnly",
  "CSKRTL2w2lAmberAlternateHeadOnly",
  "CSKRTL3w1lAmberAlternateHeadOnly",
  "CSKRTL3w1lAmberCenterHeadOnly"};
 const string Controller="CSKRTLControlBox01";
 AmberToolPrefab _tool;
 Entity _selected;
 AmberPlacement _draft;
 AmberOptions _options;
 bool _copy,_moving,_panel;
 readonly PanelCommandQueue _commands=new PanelCommandQueue();
 bool _rotating,_rotationModified;
 float _startMouseX,_startAngle;
 public override string toolID=>"TrafficLightIntoKorea.Amber";
 public override PrefabBase GetPrefab()=>_tool;
 public override bool TrySetPrefab(PrefabBase prefab){if(!(prefab is AmberToolPrefab tool))return false;_tool=tool;return true;}
 public override void InitializeRaycast(){
  base.InitializeRaycast();m_ToolRaycastSystem.typeMask=TypeMask.Terrain|TypeMask.Net|((_copy||_moving)?(TypeMask)0:TypeMask.StaticObjects);
  m_ToolRaycastSystem.collisionMask=CollisionMask.OnGround|CollisionMask.Overground;
 }
 EntityQuery _objectPrefabs;
 readonly Dictionary<string,Entity> _imported=new Dictionary<string,Entity>(StringComparer.Ordinal);
 readonly HashSet<string> _toolAssets=new HashSet<string>(Assets.Concat(SignRules.Names).Concat(RoadNameRules.Names).Concat(new[]{Controller}),StringComparer.Ordinal);
 float _retryLookup;
 protected override void OnCreate(){
  base.OnCreate();
  _objectPrefabs=GetEntityQuery(ComponentType.ReadOnly<PrefabData>(),ComponentType.ReadOnly<ObjectData>());
 }
 protected override void OnStartRunning(){
  base.OnStartRunning();
  var property=typeof(Game.Input.InputManager).GetProperty("toolActionCollection",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
  var collection=property?.GetValue(Game.Input.InputManager.instance) as Game.Input.UIInputActionCollection;
  applyActionOverride=collection?.GetActionState("Place Object",GetType().Name);
  secondaryApplyActionOverride=collection?.GetActionState("Rotate Object",GetType().Name);
  applyAction.shouldBeEnabled=true;secondaryApplyAction.shouldBeEnabled=true;cancelAction.shouldBeEnabled=true;
  _retryLookup=0;UI.Install();Reset();
 }
 IndividualSignalUI UI=>World.GetExistingSystemManaged<IndividualSignalUI>();
 bool Live(Entity e)=>EntityManager.Exists(e)&&!EntityManager.HasComponent<Deleted>(e);
 bool Spawnable(Entity entity)=>EntityManager.Exists(entity)&&EntityManager.HasComponent<ObjectData>(entity)&&EntityManager.GetComponentData<ObjectData>(entity).m_Archetype.Valid;
 Entity Lookup(string name){
  if(_imported.TryGetValue(name,out var cached)&&Spawnable(cached))return cached;
  var ps=World.GetExistingSystemManaged<PrefabSystem>();
  if(ps.TryGetPrefab(new PrefabID(nameof(StaticObjectPrefab),name),out var prefab)&&ps.TryGetEntity(prefab,out var entity)&&Spawnable(entity))return entity;
  // Imported asset IDs include a content or platform hash. Resolve the registered
  // prefab entity directly and share this scan across placement and panel lookups.
  float now=UnityEngine.Time.realtimeSinceStartup;
  if(now<_retryLookup)return Entity.Null;
  _retryLookup=now+2;
  _imported.Clear();
  using(var entities=_objectPrefabs.ToEntityArray(Unity.Collections.Allocator.Temp)){
   foreach(var candidate in entities){
    if(!ps.TryGetPrefab<StaticObjectPrefab>(candidate,out var asset)||asset==null||!_toolAssets.Contains(asset.name)||!Spawnable(candidate))continue;
    if(!_imported.ContainsKey(asset.name))_imported.Add(asset.name,candidate);
   }
  }
  return _imported.TryGetValue(name,out entity)?entity:Entity.Null;
 }
 void Reset(){_selected=Entity.Null;_draft=default;_options=default;_moving=_copy=_panel=_rotating=_rotationModified=false;_commands.Clear();}
 protected override void OnStopRunning(){if(_panel)UI.HideAmber();Reset();base.OnStopRunning();}
 internal void Command(string value){if(_panel&&!string.IsNullOrEmpty(value))_commands.Enqueue(value);}
 void ClosePanel(){UI.HideAmber();Reset();}
 void Show(bool first=false){
  _panel=true;
  var icons=World.GetOrCreateSystemManaged<Game.UI.ImageSystem>();
  var assets=new List<object>();
  for(int i=0;i<Assets.Length;i++){var e=Lookup(Assets[i]);if(e!=Entity.Null)assets.Add(new {index=i,thumbnail=icons.GetThumbnail(e)});}
  var slots=Slots();
  var names=slots.Select(x=>Name(x.m_Prefab)).ToArray();
  var selections=new string[3];
  for(int i=0;i<3;i++){int v=_options.Signs[i];selections[i]=v<0?"none":v==0?"auto":SignRules.Names[v-1];}
  int roadSlot=Array.FindIndex(names,RoadNameRules.Valid);
  bool roadVisible=roadSlot>=0&&(_options.Hidden&(1<<roadSlot))==0;
  string selectedRoad=_draft.Road>0?RoadNameRules.Names[_draft.Road-1]:null;
  var selectedPrefab=selectedRoad==null?Entity.Null:Lookup(selectedRoad);
  var props=Enumerable.Range(0,slots.Length).Where(i=>SignRules.Kind(names[i])==0).Select(i=>{
   bool replacement=RoadNameRules.Valid(names[i])&&selectedPrefab!=Entity.Null;
   return new {key=i,name=replacement?selectedRoad:names[i],enabled=(_options.Hidden&(1<<i))==0,
    thumbnail=icons.GetThumbnail(replacement?selectedPrefab:slots[i].m_Prefab)};
  }).ToArray();
  var roadNames=RoadNameRules.Names.Where(n=>roadSlot>=0&&Lookup(n)!=Entity.Null).Select(name=>new {name,thumbnail=icons.GetThumbnail(Lookup(name))}).ToArray();
  UI.ShowAmber(new {amber=true,first,assets,asset=_draft.Asset,props,roadNames,selections,
   roadName=roadVisible?(selectedRoad??names[roadSlot]):null,roadNameOriginal=_draft.Road==0,
   mounts=new[]{1,2,3}.Select(k=>names.Any(n=>SignRules.Kind(n)==k)).ToArray(),signs=SignRules.Names.Where(n=>Lookup(n)!=Entity.Null).ToArray(),
   side=_draft.Offset.x,height=_draft.Offset.y,forward=_draft.Offset.z,rotation=_draft.Angle,locale=Locale.Active("TLK.Locale"),texts=IndividualLocalization.Texts()});
 }
 Transform Pose(float3 local){
  if(Assets[_draft.Asset].EndsWith("HeadOnly",StringComparison.Ordinal))local.y+=IndividualAssetRules.HeadHeight;
  var q=quaternion.RotateY(math.radians(_draft.Angle));
  return new Transform{m_Position=_draft.Pivot+math.rotate(q,_draft.Offset+local),m_Rotation=q};
 }
 Entity Spawn(Entity prefab,Transform pose){
  var e=EntityManager.CreateEntity(EntityManager.GetComponentData<ObjectData>(prefab).m_Archetype);
  EntityManager.SetComponentData(e,new PrefabRef{m_Prefab=prefab});EntityManager.SetComponentData(e,pose);
  if(EntityManager.HasComponent<Game.Rendering.CustomMeshColor>(e))EntityManager.SetComponentEnabled<Game.Rendering.CustomMeshColor>(e,false);
  if(EntityManager.HasComponent<PseudoRandomSeed>(e))EntityManager.SetComponentData(e,new PseudoRandomSeed((ushort)(1+((uint)e.Index%65534))));
  EntityManager.AddComponent<Applied>(e);EntityManager.AddComponent<BatchesUpdated>(e);
  EntityManager.AddComponent<Created>(e);EntityManager.AddComponent<Updated>(e);return e;
 }
 void Delete(Entity e){if(Live(e))EntityManager.AddComponent<Deleted>(e);}
 string Name(Entity prefab)=>AccessoryLayout.Root(prefab,World.GetExistingSystemManaged<PrefabSystem>());
 Game.Prefabs.SubObject[] Slots(){
  var prefab=Lookup(Assets[_draft.Asset]);
  if(!EntityManager.HasBuffer<Game.Prefabs.SubObject>(prefab))return Array.Empty<Game.Prefabs.SubObject>();
  using(var slots=EntityManager.GetBuffer<Game.Prefabs.SubObject>(prefab,true).ToNativeArray(Unity.Collections.Allocator.Temp))return slots.ToArray();
 }
 internal void ApplySlots(Entity root){
  var prefab=EntityManager.GetComponentData<PrefabRef>(root).m_Prefab;
  if(!EntityManager.HasBuffer<Game.Prefabs.SubObject>(prefab))return;
  var options=EntityManager.GetComponentData<AmberOptions>(root);
  var road=EntityManager.GetComponentData<AmberPlacement>(root).Road;
  var rootPose=EntityManager.GetComponentData<Transform>(root);
  var slots=EntityManager.GetBuffer<Game.Prefabs.SubObject>(prefab,true).ToNativeArray(Unity.Collections.Allocator.Temp);
  using(slots){
  var children=new List<Entity>();
  if(!EntityManager.HasBuffer<Game.Objects.SubObject>(root))EntityManager.AddBuffer<Game.Objects.SubObject>(root);
  foreach(var child in EntityManager.GetBuffer<Game.Objects.SubObject>(root))if(Live(child.m_SubObject))children.Add(child.m_SubObject);
  var kept=new List<Entity>();
  for(int i=0;i<slots.Length;i++){
   var slot=slots[i];var target=slot.m_Prefab;string name=Name(target);int kind=SignRules.Kind(name);
   if((options.Hidden&(1<<i))!=0)continue;
   if(kind>0){int v=options.Signs[kind-1];if(v<0)continue;if(v>0)target=Lookup(SignRules.Names[v-1]);}
   if(RoadNameRules.Valid(name)&&road>0)target=Lookup(RoadNameRules.Names[road-1]);
   if(target==Entity.Null)continue;
   var pos=slot.m_Position;var rot=slot.m_Rotation;
   if(slot.m_ParentIndex>=0&&EntityManager.HasBuffer<SubMesh>(prefab)){
    var meshes=EntityManager.GetBuffer<SubMesh>(prefab,true);
    if(slot.m_ParentIndex<meshes.Length){var mesh=meshes[slot.m_ParentIndex];pos=mesh.m_Position+math.rotate(mesh.m_Rotation,pos);rot=math.mul(mesh.m_Rotation,rot);}
   }
   var pose=new Transform(rootPose.m_Position+math.rotate(rootPose.m_Rotation,pos),math.mul(rootPose.m_Rotation,rot));
   var e=children.Find(c=>EntityManager.HasComponent<PrefabRef>(c)&&EntityManager.GetComponentData<PrefabRef>(c).m_Prefab==target);
   if(e==Entity.Null){e=Spawn(target,pose);EntityManager.AddComponentData(e,new Owner{m_Owner=root});}
   else{children.Remove(e);if(!EntityManager.GetComponentData<Transform>(e).Equals(pose)){EntityManager.SetComponentData(e,pose);EntityManager.AddComponent<Updated>(e);}}
   EntityManager.AddComponentData(e,new AmberAttachment{Parent=root});
   kept.Add(e);
  }
  foreach(var e in children)Delete(e);
  var buffer=EntityManager.GetBuffer<Game.Objects.SubObject>(root);buffer.Clear();
  foreach(var e in kept)buffer.Add(new Game.Objects.SubObject{m_SubObject=e});
 }
 }
 void Commit(){
  var prefab=Lookup(Assets[_draft.Asset]);if(prefab==Entity.Null)return;
  if(!Live(_selected)||EntityManager.GetComponentData<PrefabRef>(_selected).m_Prefab!=prefab){
   Delete(_draft.Box);Delete(_draft.Sign);Delete(_selected);_draft.Box=_draft.Sign=Entity.Null;
   _selected=Spawn(prefab,Pose(float3.zero));EntityManager.AddComponent<AmberPlacement>(_selected);
  }else{EntityManager.SetComponentData(_selected,Pose(float3.zero));EntityManager.AddComponent<Updated>(_selected);}
  Delete(_draft.Box);Delete(_draft.Sign);_draft.Box=_draft.Sign=Entity.Null;
  EntityManager.AddComponentData(_selected,_options);
  EntityManager.SetComponentData(_selected,_draft);
 }
 internal void Migrate(Entity root){
  var legacy=EntityManager.GetComponentData<AmberPlacement>(root);
  if(legacy.Asset<0||legacy.Asset>=Assets.Length||Lookup(Assets[legacy.Asset])==Entity.Null)return;
  var selected=_selected;var draft=_draft;var options=_options;
  try{
   _selected=root;_draft=legacy;_options=default;var slots=Slots();
   if(slots.Length==0)return;
   for(int i=0;i<slots.Length;i++){
    var name=Name(slots[i].m_Prefab);
    if((name==Controller&&!Live(legacy.Box))||(RoadNameRules.Valid(name)&&legacy.Road==0))_options.Hidden|=1<<i;
   }
   Commit();ApplySlots(_selected);
  }finally{_selected=selected;_draft=draft;_options=options;}
 }
 bool SelectRoadName(int road){
  if(road<0||road>RoadNameRules.Names.Length)return false;
  if(road>0&&Lookup(RoadNameRules.Names[road-1])==Entity.Null)return false;
  if(road>0){
   var slots=Slots();
   for(int i=0;i<slots.Length;i++){
    if(RoadNameRules.Valid(Name(slots[i].m_Prefab)))_options.Hidden&=~(1<<i);
   }
  }
  _draft.Road=road;
  return true;
 }
 void Edit(string value){
  if(value=="close"){ClosePanel();return;}
  if(value=="delete"){Delete(_draft.Box);Delete(_draft.Sign);Delete(_selected);Sound(Cue.Remove);ClosePanel();return;}
  if(value=="copy"||value=="move"){
   UI.HideAmber();_panel=false;_moving=value=="move";_copy=!_moving;
   if(_copy){_selected=Entity.Null;_draft.Box=_draft.Sign=Entity.Null;}
   _commands.Clear();InitializeRaycast();return;
  }
  var cmd=value.Split(':');
  if(cmd.Length==3&&cmd[0]=="prop"&&int.TryParse(cmd[1],out int slot)&&slot>=0&&slot<Slots().Length){
   if(cmd[2]=="0")_options.Hidden|=1<<slot;else _options.Hidden&=~(1<<slot);
  }else if(cmd.Length==3&&cmd[0]=="sign"&&int.TryParse(cmd[1],out int kind)&&kind>=1&&kind<=3){
   if(cmd[2]!="auto"&&cmd[2]!="none"&&(SignRules.Kind(cmd[2])!=kind||Lookup(cmd[2])==Entity.Null))return;
   _options.Signs[kind-1]=cmd[2]=="none"?-1:Array.IndexOf(SignRules.Names,cmd[2])+1;
  }else if(cmd.Length==2&&cmd[0]=="roadname"){
   int road=Array.IndexOf(RoadNameRules.Names,cmd[1])+1;
   if((road==0&&cmd[1]!="")||!SelectRoadName(road))return;
  }else {
   var parts=value.Split(':');if(parts.Length!=2||!float.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out var v)||!math.isfinite(v))return;
   switch(parts[0]){
    case "asset":if(v!=(int)v||v<0||v>=Assets.Length||Lookup(Assets[(int)v])==Entity.Null)return;_draft.Asset=(int)v;break;
    case "road":if(v!=(int)v||!SelectRoadName((int)v))return;break;
    case "rotation":_draft.Angle=math.clamp(v,-180,180);break;
    case "height":_draft.Offset.y=math.clamp(v,-8,8);break;
    case "side":_draft.Offset.x=math.clamp(v,-12,12);break;
    case "forward":_draft.Offset.z=math.clamp(v,-12,12);break;
    default:return;
   }
  }
  Commit();Show();
 }
 Entity Find(Entity e){
  if(Live(e)&&EntityManager.HasComponent<AmberAttachment>(e))e=EntityManager.GetComponentData<AmberAttachment>(e).Parent;
  if(Live(e)&&EntityManager.HasComponent<Owner>(e)&&!EntityManager.HasComponent<AmberPlacement>(e))e=EntityManager.GetComponentData<Owner>(e).m_Owner;
  return Live(e)&&EntityManager.HasComponent<AmberPlacement>(e)?e:Entity.Null;
 }
 void Highlight(float3 center){
  var overlay=World.GetOrCreateSystemManaged<Game.Rendering.OverlayRenderSystem>();
  var buffer=overlay.GetBuffer(out var dependency);dependency.Complete();
  var rim=new UnityEngine.Color(.35f,.84f,1,.95f);
  var fill=new UnityEngine.Color(.35f,.84f,1,.13f);
  const Game.Rendering.OverlayRenderSystem.StyleFlags projected=Game.Rendering.OverlayRenderSystem.StyleFlags.Projected;
  buffer.DrawCircle(rim,fill,.09f,projected,new float2(0,1),center,2.4f);
  var arm=math.rotate(quaternion.RotateY(math.radians(_draft.Angle)),new float3(1.2f,0,0));
  buffer.DrawLine(rim,rim,0,projected,new Colossal.Mathematics.Line3.Segment(center,center+arm),.09f,default);
  overlay.AddBufferWriter(default);
 }
 // Same mouse delta and release ordering as ObjectToolSystem's single-prop mode.
 bool RotateHighlight(bool valid,float3 point){
  var rotate=secondaryApplyAction;
  float mouseX=Game.Input.InputManager.instance.mousePosition.x;
  if(!_rotating){
   if(!valid||!rotate.WasPressedThisFrame())return false;
   _startMouseX=mouseX;
   _startAngle=_draft.Angle;
   _rotationModified=false;
   _rotating=true;
  }
  if(rotate.WasReleasedThisFrame()){
   if(!_rotationModified)_draft.Angle=AmberPropRotation.Click(_draft.Angle);
   _rotating=false;
   if(_panel&&_draft.Angle!=_startAngle){Commit();Show();}
  }else if(!rotate.IsPressed()){
   _rotating=false;
   _draft.Angle=_startAngle;
  }else if(mouseX!=_startMouseX){
   _draft.Angle=AmberPropRotation.Drag(_startAngle,mouseX-_startMouseX);
   _rotationModified=true;
  }
  if(_panel)Highlight(Pose(float3.zero).m_Position);
  else if(valid)Highlight(point);
  return true;
 }
 protected override JobHandle OnUpdate(JobHandle deps){
  deps.Complete();
  bool valid=GetRaycastResult(out Entity owner,out RaycastHit hit)&&math.all(math.isfinite(hit.m_HitPosition));
  if(_panel&&!Live(_selected)){ClosePanel();return deps;}
  if(RotateHighlight(valid,hit.m_HitPosition))return deps;
  if(_panel){
   if(cancelAction.WasPressedThisFrame()){ClosePanel();return deps;}
   while(_panel&&_commands.Count>0)Edit(_commands.Dequeue());
   if(_panel)Highlight(Pose(float3.zero).m_Position);
   return deps;
  }
  if(_moving&&!Live(_selected)){Reset();InitializeRaycast();return deps;}
  if((_moving||_copy)&&cancelAction.WasPressedThisFrame()){
   Sound(Cue.Cancel);if(_moving){_moving=false;_draft=EntityManager.GetComponentData<AmberPlacement>(_selected);Show(true);}else Reset();
   InitializeRaycast();return deps;
  }
  if(cancelAction.WasPressedThisFrame()){m_ToolSystem.activeTool=World.GetOrCreateSystemManaged<DefaultToolSystem>();return deps;}
  if(!valid)return deps;
  var point=hit.m_HitPosition;
  var pick=(_copy||_moving)?Entity.Null:Find(hit.m_HitEntity);
  if(!_copy&&!_moving&&pick==Entity.Null)pick=Find(owner);
  Highlight(pick==Entity.Null?point:EntityManager.GetComponentData<Transform>(pick).m_Position);
  if(!applyAction.WasPressedThisFrame())return deps;
  if(pick!=Entity.Null){_selected=pick;_draft=EntityManager.GetComponentData<AmberPlacement>(pick);if(!EntityManager.HasComponent<AmberOptions>(pick))Migrate(pick);
   _draft=EntityManager.GetComponentData<AmberPlacement>(pick);
   _options=EntityManager.HasComponent<AmberOptions>(pick)?EntityManager.GetComponentData<AmberOptions>(pick):default;}
  else{
   if(Lookup(Assets[_draft.Asset])==Entity.Null){int index=Array.FindIndex(Assets,n=>Lookup(n)!=Entity.Null);if(index<0){Sound(Cue.Fail);return deps;}_draft.Asset=index;}
   if(!_copy&&!_moving){
    // Use the sign selector for sign slots so users can enable them later.
    _options=new AmberOptions{Signs=new int3(0,-1,-1)};
    var mounts=Slots();
    for(int i=0;i<mounts.Length;i++)
     if(SignRules.Kind(Name(mounts[i].m_Prefab))==0)_options.Hidden|=1<<i;
   }
   _draft.Pivot=point;if(_copy||_moving){var horizontal=_draft.Offset;horizontal.y=0;_draft.Pivot-=math.rotate(quaternion.RotateY(math.radians(_draft.Angle)),horizontal);}Commit();
  }
  if(Live(_selected))Sound(pick!=Entity.Null?Cue.Select:_moving?Cue.Move:Cue.Place);
  _moving=_copy=false;InitializeRaycast();Show(true);return deps;
 }
}
}
