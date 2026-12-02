using System;
using System.Collections.Generic;
using Game.SceneFlow;

namespace TrafficLightIntoKorea {
 internal static class IndividualLocalization {
  internal static Dictionary<string,string> Texts(){
   var result=new Dictionary<string,string>();
   var active=GameManager.instance.localizationManager.activeDictionary;
   var english=Locale.Entries("en-US");
   foreach(var entry in Locale.Entries("ko-KR")){
    if(!entry.Key.StartsWith("TLK.Individual.",StringComparison.Ordinal) &&
       !entry.Key.StartsWith("TLK.Amber.",StringComparison.Ordinal))continue;
    result[entry.Value]=active.TryGetValue(entry.Key,out var value)?value:english[entry.Key];
   }
   return result;
  }
 }
}
