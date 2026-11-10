namespace Rostok.Core {
 public sealed class HintPrioritySlot {
  public string Key { get; private set; }
  public int Priority { get; private set; }
  public float ExpiresAt { get; private set; }
  public bool Request(string key,int priority,float now,float seconds) {
   Expire(now);
   if(Key!=null && Key!=key && Priority>priority)return false;
   Key=key;Priority=priority;ExpiresAt=now+seconds;return true;
  }
  public void Expire(float now){if(Key!=null&&now>=ExpiresAt)Clear();}
  public void Clear(){Key=null;Priority=0;ExpiresAt=0;}
  public void Remove(string key){if(Key==key)Clear();}
 }
}
