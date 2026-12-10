using System;
namespace TrafficLightIntoKorea {
internal static class NearPedestrianMergeRules {
 // Explicit placement chooses the destination walk group even when the source has a different crossing.
 internal static int MergeState(int vehicle,int walk)=>(vehicle&15)|(walk&240);
 internal static bool ManualCandidate(int vehicleMask,int walkVehicleMask,int walkMask,float distanceSquared,float rise,bool restoring)=>
  vehicleMask!=0&&walkVehicleMask==0&&walkMask!=0&&distanceSquared<=(restoring?.25f:2.25f)&&Math.Abs(rise)<=1.5f;
 internal static bool Compatible(int vehicleMask,int existingPedestrianMask,int pedestrianMask,float distanceSquared,float rise) =>
  vehicleMask!=0&&pedestrianMask!=0&&(existingPedestrianMask==0||existingPedestrianMask==pedestrianMask)&&distanceSquared<=16f&&Math.Abs(rise)<=.75f;
 internal static bool SameEnd(float va,float vb,float pa,float pb,float vehicleRadiusSquared=16f) =>
  Math.Min(va,vb)<=vehicleRadiusSquared&&Math.Min(pa,pb)<=16f&&Math.Abs(va-vb)>1f&&Math.Abs(pa-pb)>1f&&(va<vb)==(pa<pb);
}
}
