using System;
namespace TrafficLightIntoKorea {
internal static class IndividualAssetRules {
 internal const float HeadHeight=4.786329f;
 internal static bool Head(string name){
  switch(name){
   case "CSKRTL3w1lHeadOnly":
   case "CSKRTL3w1lLeftHeadOnly":
   case "CSKRTL3w2lHeadOnly":
   case "CSKRTL3w2lLeftHeadOnly":
   case "CSKRTL4w1lHeadOnly":
   case "CSKRTL4w2lHeadOnly":
    return true;
   default:return false;
  }
 }
 internal static bool Lamps(string name,int count){
  if(string.IsNullOrEmpty(name))return false;
  bool head=Head(name);
  return name.StartsWith(count==3?(head?"CSKRTL3w":"CSKR3w"):(head?"CSKRTL4w":"CSKR4w"),StringComparison.OrdinalIgnoreCase);
 }
 internal static bool KoreanVehicle(string name)=>Head(name)||!string.IsNullOrEmpty(name)
  &&name.IndexOf("CSKR",StringComparison.OrdinalIgnoreCase)>=0
  &&name.IndexOf("TrafficLight",StringComparison.OrdinalIgnoreCase)>=0
  &&name.IndexOf("Car",StringComparison.OrdinalIgnoreCase)>=0;
}
}
