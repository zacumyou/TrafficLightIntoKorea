using Unity.Mathematics;
using Colossal.Mathematics;

namespace TrafficLightIntoKorea {
 internal static class AmberPropRotation {
  static float Heading(quaternion rotation){
   var forward=math.rotate(rotation,new float3(0,0,1));
   return math.degrees(math.atan2(forward.x,forward.z));
  }

  internal static float Drag(float startDegrees,float pixels){
   float radians=pixels*(2f*math.PI)*.002f;
   var start=quaternion.RotateY(math.radians(startDegrees));
   return Heading(math.normalizesafe(math.mul(start,quaternion.RotateY(radians)),quaternion.identity));
  }

  internal static float Click(float degrees){
   // Native SnapJob.AlignRotation for a ground prop with no attachment parent.
   var rotation=math.normalizesafe(math.mul(quaternion.RotateY(math.radians(degrees)),quaternion.RotateY(math.PI/4f)),quaternion.identity);
   var up=math.rotate(rotation,new float3(0,1,0));
   var basis=math.mul(quaternion.LookRotationSafe(up,new float3(1,0,0)),quaternion.RotateX(math.PI/2f));
   float best=float.MaxValue;
   var result=rotation;
   for(int i=0;i<8;i++){
    var candidate=math.mul(basis,quaternion.RotateY(i*(math.PI/4f)));
    float error=MathUtils.RotationAngle(rotation,candidate);
    if(error<best){best=error;result=candidate;}
   }
   return Heading(math.normalizesafe(result,quaternion.identity));
  }
 }
}
