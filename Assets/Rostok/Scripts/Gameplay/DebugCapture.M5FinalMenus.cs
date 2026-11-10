using System.Collections;
using Rostok.Runtime;
using Rostok.UI;
using Rostok.UI.Hints;
using Rostok.Gameplay.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
namespace Rostok.Gameplay {
 public sealed partial class DebugCapture {
  IEnumerator M5FinalMenus() {
   var app=RostokApp.Instance;app.Progress.TutorialCompleted=true;app.Progress.CalibrationOffered=true;
   SceneManager.LoadScene("MainMenu");yield return new WaitForSecondsRealtime(.6f);
   var menu=FindFirstObjectByType<MainMenuScreen>();
   yield return M5ATapSign(menu.Signs,2);Require(Read<bool>(menu,"_settingsOpen"),"Touch Settings");
   var settings=Read<SettingsScreen>(menu,"_settings");
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Удобство");yield return Capture("touch_settings_comfort");yield return M5ABack();
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Управление");yield return Capture("touch_settings_controls");
   yield return M5ATapRow(Read<TagList>(settings,"_list"),"Калибровка");
   var calibration=Read<CalibrationScreen>(settings,"_calibration");
   Require(Read<TagList>(calibration,"_backList").Index==1,"Calibration primary focus");yield return Capture("touch_calibration_primary");
   yield return M5ATapRow(Read<TagList>(calibration,"_backList"),"Начать замер");Require(calibration.Session!=null,"Touch calibration start");
   yield return M5ABack();yield return M5ABack();yield return M5ABack();Require(!Read<bool>(menu,"_settingsOpen"),"Settings Back");
   yield return M5ATapSign(menu.Signs,3);Require(Read<bool>(menu,"_metaOpen"),"Touch notebook");
   var meta=Read<MetaScreen>(menu,"_meta");yield return M5ATapRow(meta.List,"Результаты комнат");Require(meta.Section!="contents","Notebook room tap");
   yield return Capture("touch_notebook_rooms");yield return M5ABack();yield return M5ABack();
   yield return M5ATapSign(menu.Signs,1);yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().PhaseName=="Selection",8,"Garden selector");
   Require(WorldHintIcon.Suppressed,"World icons over room selection");
   foreach(var icon in FindObjectsByType<WorldHintIcon>(FindObjectsSortMode.None)) {var element=Read<VisualElement>(icon,"_icon");Require(element==null||element.resolvedStyle.opacity<.01f,"Room selector icon opacity");}
   var c=FindFirstObjectByType<LevelController>();yield return Capture("touch_room_selection");yield return M5ATapSign(c.World.LevelSigns,0);
   yield return Until(()=>FindFirstObjectByType<LevelController>()&&FindFirstObjectByType<LevelController>().PhaseName=="Intro",5,"Room sign touch");
   c=FindFirstObjectByType<LevelController>();yield return Capture("touch_room_start");
   yield return M5ATapElement(FindFirstObjectByType<UiRoot>().Root.Q<VisualElement>("room-start"));Require(c.IsPlaying,"Touch room start");
   yield return M5ABack();Require(c.PhaseName=="Paused","Immediate system Back");
   yield return M5ATapRow(Read<TagList>(c,"_choices"),"Продолжить");Require(c.IsPlaying,"Touch Resume");
  }
 }
}
