using NUnit.Framework;
using Rostok.UI;
using Rostok.Gameplay;
using UnityEngine;
namespace Rostok.Tests
{
    public sealed class M5MenuLayoutTests
    {
        [Test] public void BackIsLastVisuallyAndThePrimaryActionGetsFocus()
        {
            var list=new TagList(null); var back=list.AddBack("Назад",()=>{});
            var action=list.Add("Начать замер",null,()=>{}); list.Add("Без замера",null,()=>{});
            Assert.That(list.Items[list.Index],Is.SameAs(action));
            Assert.That(list.Container[list.Container.childCount-1],Is.SameAs(back.Root));
        }
        [Test] public void ContinueUsesPlayAndKeepsTheMainFocus()
        {
            var list=new TagList(null); list.SetBackAction(()=>{}); var action=list.AddPlay("Продолжить",()=>{}); list.Add("К комнатам",null,()=>{});
            list.SelectFirstContent(); Assert.That(list.Items[list.Index],Is.SameAs(action)); Assert.That(action.IsBack,Is.False);
        }
        [Test] public void NativePointerAdapterIsInstalledForEverySignMenu()
        {
            var root=new GameObject("runtime room menu");
            try { var menu=root.AddComponent<SignMenu>(); typeof(SignMenu).GetMethod("Awake",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(menu,null); Assert.That(root.GetComponent<MenuSignPointerInput>(),Is.Not.Null); }
            finally { Object.DestroyImmediate(root); }
        }
        [Test] public void CameraBumpIsDisabledWithAccessibilityEffects()
        {
            var root=new GameObject("camera bump");
            try { var camera=root.AddComponent<FollowCamera>(); camera.ManualUpdate=true; camera.Snap(Vector3.zero); var before=root.transform.position; camera.Bump(false); camera.Advance(.03f); Assert.That(root.transform.position,Is.EqualTo(before)); camera.Bump(true); camera.Advance(.03f); Assert.That(Vector3.Distance(root.transform.position,before),Is.InRange(.001f,.04f)); camera.Advance(.15f); Assert.That(root.transform.position,Is.EqualTo(before)); }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
