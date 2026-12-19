using System;
using System.Collections.Generic;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
namespace TrafficLightIntoKorea {
// Only render meshes are copied. Sign metadata must not change road rules.
internal sealed class SignAssets {
 internal const string Prefix="TLK_RuntimeSign_";
 private static readonly Colossal.Logging.ILog Log=Colossal.Logging.LogManager.GetLogger("TrafficLightIntoKorea.Signs").SetShowsErrorsInUI(false);
 private readonly Dictionary<string,StaticObjectPrefab> _proxies=new Dictionary<string,StaticObjectPrefab>();
 private readonly Dictionary<string,string> _issues=new Dictionary<string,string>();
 private readonly HashSet<string> _ready=new HashSet<string>();
 private readonly Dictionary<string,float> _waiting=new Dictionary<string,float>();
 private Dictionary<string,StaticObjectPrefab> _alternatives;
 private float _next;
 private int _attempt;
 internal int Count=>_ready.Count;
 internal int Revision{get;private set;}
 internal void Retry(){
  _attempt=0;
  _next=0;
  _check=0;
  _report=true;
  _waiting.Clear();
  _alternatives=null;
  _issues.Clear();
  Log.Info("Sign discovery requested, expected="+SignRules.Names.Length);
 }
 private void Issue(string name,string reason){
  if(_issues.TryGetValue(name,out var last)&&last==reason)return;
  _issues[name]=reason;
  Log.Warn($"attempt={_attempt} prefab={name} stage={reason}");
 }
 private static StaticObjectPrefab Lookup(PrefabSystem ps,string name){
  if(ps.TryGetPrefab(new PrefabID(nameof(StaticObjectPrefab),name),out var prefab)
     &&prefab is StaticObjectPrefab obj&&obj!=null&&obj.name==name)return obj;
  return null;
 }
 private static bool HasMesh(StaticObjectPrefab p)=>p!=null&&p.m_Meshes!=null&&p.m_Meshes.Length>0;
 private static Dictionary<string,StaticObjectPrefab> FindAlternatives(PrefabSystem ps,EntityManager em){
  var result=new Dictionary<string,StaticObjectPrefab>();
  using(var query=em.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>(),ComponentType.ReadOnly<ObjectData>()))
  using(var entities=query.ToEntityArray(Allocator.Temp)){
   foreach(var e in entities){
    if(!ps.TryGetPrefab<StaticObjectPrefab>(e,out var p)||!HasMesh(p)||SignRules.Kind(p.name)==0)continue;
    if(!result.ContainsKey(p.name))result.Add(p.name,p);
   }
  }
  return result;
 }
 // Called before PrefabInitializeSystem. Entity archetypes become valid in a later pass.
 internal void Prepare(PrefabSystem ps,EntityManager em){
  float now=Time.realtimeSinceStartup;
  if(ps==null||now<_next)return;
  _attempt++;
  int budget=2;
  bool scanned=false;
  foreach(string name in SignRules.Names){
   try{
    if(Resolve(name,ps,em)!=Entity.Null){
     _waiting.Remove(name);
     continue;
    }
    string id=Prefix+name;
    var existing=Lookup(ps,id);
    if(existing!=null){
     _proxies[name]=existing;
     if(Resolve(name,ps,em)!=Entity.Null)continue;
     id+="_Recovery";
     var recovery=Lookup(ps,id);
     if(recovery!=null){
      _proxies[name]=recovery;
      continue;
     }
     if(!_waiting.TryGetValue(name,out float since)){
      _waiting[name]=now;
      continue;
     }
     if(now-since<10f)continue;
     Issue(name,"retrying invalid proxy as "+id);
    }
    if(budget==0)continue;
    var source=Lookup(ps,name);
    if(!HasMesh(source)){
     if(!scanned&&(_alternatives==null||_attempt%10==0)){
      _alternatives=FindAlternatives(ps,em);
      scanned=true;
     }
     if(_alternatives.TryGetValue(name,out var fallback)&&HasMesh(fallback))source=fallback;
     if(!HasMesh(source)){
      Issue(name,source==null?"source missing":"source mesh missing");
      continue;
     }
    }
    budget--;
    var proxy=ScriptableObject.CreateInstance<StaticObjectPrefab>();
    proxy.name=id;
    proxy.m_Meshes=source.m_Meshes;
    proxy.m_Circular=source.m_Circular;
    if(ps.AddPrefab(proxy)){
     _proxies[name]=proxy;
     _waiting[name]=now;
    }
    else{
     UnityEngine.Object.Destroy(proxy);
     Issue(name,"AddPrefab rejected");
    }
   }catch(Exception error){Issue(name,"registration "+error);}
  }
  _next=now+(budget==0?.1f:_attempt<10?2f:30f);
 }
 private bool _report;
 private float _check;
 internal void Check(PrefabSystem ps,EntityManager em){
  float now=Time.realtimeSinceStartup;
  if(now<_check)return;
  int previous=Revision;
  foreach(string name in SignRules.Names){
   if(Resolve(name,ps,em)!=Entity.Null){
    if(_ready.Add(name))Revision++;
    _issues.Remove(name);
   }else{
    if(_ready.Remove(name)){Revision++;_next=0;}
    if(_proxies.TryGetValue(name,out var p)){
     if(_waiting.TryGetValue(name,out float started)&&now-started<2f)continue;
     if(p!=null&&!HasMesh(p)){Issue(name,"proxy mesh missing");continue;}
     if(p==null||!ps.TryGetEntity(p,out var entity)||!em.Exists(entity))Issue(name,"proxy entity missing");
     else Issue(name,"proxy "+entity+" "+(em.HasComponent<ObjectData>(entity)?"invalid archetype":"ObjectData missing"));
    }else if(_attempt==0)Issue(name,"waiting for PrefabUpdate");
   }
  }
  if(previous!=Revision||_report){
   _report=false;
   Log.Info($"attempt={_attempt} ready={Count}/{SignRules.Names.Length} registered={_proxies.Count}");
  }
  _check=now+(Count==SignRules.Names.Length?10f:1f);
 }
 internal Entity Resolve(string name,PrefabSystem ps,EntityManager em){
  if(ps!=null&&name!=null&&_proxies.TryGetValue(name,out var p)&&HasMesh(p)&&ps.TryGetEntity(p,out var e)
     &&em.Exists(e)&&em.HasComponent<ObjectData>(e)&&em.GetComponentData<ObjectData>(e).m_Archetype.Valid)return e;
  return Entity.Null;
 }
}
}
