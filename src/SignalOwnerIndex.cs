using System.Collections.Generic;

namespace TrafficLightIntoKorea {
 // Sources can change junctions when roads are rebuilt. Keep both directions together.
 internal sealed class SignalOwnerIndex<T> {
  private readonly Dictionary<T,T> owners = new Dictionary<T,T>();
  private readonly Dictionary<T,List<T>> groups = new Dictionary<T,List<T>>();
  private static readonly List<T> empty = new List<T>();

  internal IReadOnlyList<T> Sources(T owner) => groups.TryGetValue(owner,out var group) ? group : empty;
  internal bool ContainsKey(T source) => owners.ContainsKey(source);

  internal void Set(T source,T owner) {
   if(owners.TryGetValue(source,out var previous)) {
    if(EqualityComparer<T>.Default.Equals(previous,owner)) return;
    Remove(source);
   }
   if(!groups.TryGetValue(owner,out var group)) groups.Add(owner,group=new List<T>());
   group.Add(source);
   owners.Add(source,owner);
  }

  internal void Remove(T source) {
   if(!owners.TryGetValue(source,out var owner)) return;
   owners.Remove(source);
   var group=groups[owner];
   group.Remove(source);
   if(group.Count==0) groups.Remove(owner);
  }

  internal void RemoveOwner(T owner) {
   if(!groups.TryGetValue(owner,out var group)) return;
   foreach(var source in group) owners.Remove(source);
   groups.Remove(owner);
  }

  internal void Clear() { owners.Clear(); groups.Clear(); }
 }
}
