using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.UIElements;
namespace Rostok.UI
{
    public sealed partial class UiRoot
    {
        VisualElement _noticeIcon, _noticeBar;
        public string NotificationText => _toast != null && _toast.ClassListContains("toast--visible") ? _toast.text : "";
        public string NotificationIcon { get; private set; }
        public float NotificationProgress { get; private set; } = -1f;
        public void Notify(string text, string icon = null, float seconds = 2.4f, float progress = -1f, bool coActivation = false)
        {
            if (_toast == null) return;
            _toast.enableRichText=true;_toast.text = text; _toast.style.visibility = Visibility.Visible;
            _toast.EnableInClassList("toast--lilac", coActivation); _toast.AddToClassList("toast--visible");
            _toastUntil = Time.unscaledTime + seconds; NotificationProgress = progress;
            if (_noticeIcon == null) {
                _noticeIcon = new VisualElement { name="notification-icon", pickingMode=PickingMode.Ignore };
                _noticeIcon.style.position=Position.Absolute; _noticeIcon.style.left=18; _noticeIcon.style.top=18;
                _noticeIcon.style.width=40; _noticeIcon.style.height=40;
                _toast.Add(_noticeIcon);
                _noticeBar = new VisualElement { name="notification-progress", pickingMode=PickingMode.Ignore };
                _noticeBar.style.position=Position.Absolute; _noticeBar.style.left=12; _noticeBar.style.bottom=4; _noticeBar.style.height=4;
                _noticeBar.style.backgroundColor=new Color(.91f,.75f,.46f); _toast.Add(_noticeBar);
            }
            if (NotificationIcon != icon) { _noticeIcon.Clear(); if (!string.IsNullOrEmpty(icon)) _noticeIcon.Add(HintIcons.Create(icon,40)); }
            NotificationIcon=icon; _noticeIcon.style.display=string.IsNullOrEmpty(icon)?DisplayStyle.None:DisplayStyle.Flex;
            _toast.style.paddingLeft=string.IsNullOrEmpty(icon)?24:78;
            _noticeBar.style.display=progress>=0?DisplayStyle.Flex:DisplayStyle.None; _noticeBar.style.width=Length.Percent(Mathf.Clamp01(progress)*95);
            LayoutNotification();
        }
        public void HideNotification() { _toast?.RemoveFromClassList("toast--visible"); _toastUntil=0; NotificationProgress=-1f; }
        void LayoutNotification()
        {
            if (_toast == null || Safe == null) return;
            float available=Safe.resolvedStyle.width; if (!(available>0)) return;
            float width=Mathf.Min(940f,Mathf.Max(280f,available-360f));
            _toast.style.left=(available-width)*.5f; _toast.style.right=StyleKeyword.Auto; _toast.style.width=width;
            _toast.style.top=70; _toast.style.bottom=StyleKeyword.Auto; _toast.style.minHeight=70;
            _toast.style.paddingTop=16; _toast.style.paddingBottom=16; _toast.style.paddingRight=18;
            _toast.style.whiteSpace=WhiteSpace.Normal; _toast.style.fontSize=30;
            _toast.style.unityTextAlign=TextAnchor.MiddleLeft;
            _toast.style.flexShrink=0;
            _toast.style.backgroundColor=new Color(.035f,.095f,.075f,.96f);
            _toast.style.borderTopLeftRadius=_toast.style.borderTopRightRadius=10;
            _toast.style.borderBottomLeftRadius=_toast.style.borderBottomRightRadius=10;
            _toast.style.translate=new Translate(0,0);
        }
    }
}
