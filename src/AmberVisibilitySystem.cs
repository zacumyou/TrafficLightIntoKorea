using Game;
using Game.Common;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace TrafficLightIntoKorea {
 // A roadside placement can overlap the road geometry by design. Only release
 // overlap suppression on explicitly placed warning lights and their own props.
 public partial class AmberVisibilitySystem : GameSystemBase {
  EntityQuery _blocked;
  protected override void OnCreate(){
   base.OnCreate();
   _blocked=GetEntityQuery(new EntityQueryDesc {
    All=new[]{ComponentType.ReadOnly<Overridden>()},
    Any=new[]{ComponentType.ReadOnly<AmberPlacement>(),ComponentType.ReadOnly<AmberAttachment>()},
    None=new[]{ComponentType.ReadOnly<Deleted>(),ComponentType.ReadOnly<Temp>()}
   });
   RequireForUpdate(_blocked);
  }
  protected override void OnUpdate(){
   using(var entities=_blocked.ToEntityArray(Allocator.Temp)){
    foreach(var entity in entities){
     EntityManager.RemoveComponent<Overridden>(entity);
     EntityManager.AddComponent<Updated>(entity);
     EntityManager.AddComponent<BatchesUpdated>(entity);
    }
   }
  }
 }
}
