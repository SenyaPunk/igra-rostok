using System.Collections.Generic;
using NUnit.Framework;
using Rostok.Core;
namespace Rostok.Tests {
 public sealed class InteractionPraiseTests {
  [Test] public void PraiseUsesAllPhrasesWithoutRepeatingNeighbours() {
   var praise=new InteractionPraise(42);var seen=new HashSet<string>();string previous=null;
   for(int i=0;i<200;i++){string next=praise.Next();Assert.That(next,Is.Not.EqualTo(previous));seen.Add(next);previous=next;}
   Assert.That(seen.Count,Is.EqualTo(8));
  }
 }
}
