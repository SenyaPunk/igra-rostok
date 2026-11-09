using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ControlTermsTests
    {
        [Test] public void BothVocabularies_HaveFiveLessonsWithPauseFallback()
        {
            foreach (var t in new[] { ControlTerms.Emg, ControlTerms.Pattern, ControlTerms.EmgMoving, ControlTerms.Pattern2 })
            {
                Assert.AreEqual(5, t.Lessons.Count);
                for (int i = 0; i < 5; i++)
                {
                    if(i!=3)Assert.AreEqual(ControlTerms.Emg.Lessons[i].Kind, t.Lessons[i].Kind);
                    Assert.IsFalse(string.IsNullOrEmpty(t.Lessons[i].Instruction));
                    Assert.IsFalse(string.IsNullOrEmpty(t.Lessons[i].Praise));
                }
            }
        }

        [Test] public void PatternTexts_DoNotMentionMuscles()
        {
            foreach (var terms in new[] { ControlTerms.Pattern, ControlTerms.Pattern2 })
            {
                foreach (var text in AllCopy(terms)) StringAssert.DoesNotContain("мышц", text.ToLowerInvariant());
            }
        }

        [Test] public void GripReplacesHookAndGustCopyInEveryControlScheme()
        {
            foreach (var terms in new[] { ControlTerms.Emg, ControlTerms.Pattern, ControlTerms.EmgMoving, ControlTerms.Pattern2 })
            {
                Assert.IsFalse(terms.Lessons.Exists(l=>l.Kind==LessonKind.Grip));
                Assert.IsTrue(terms.Lessons.Exists(l=>l.Id=="deliver"));
                Assert.IsFalse(string.IsNullOrEmpty(terms.GripForceHint));
                foreach (var text in AllCopy(terms))
                {
                    StringAssert.DoesNotContain("крюк", text.ToLowerInvariant());
                    StringAssert.DoesNotContain("порыв", text.ToLowerInvariant());
                }
            }
        }

        [Test] public void MirroringNamesPhysicalSidesAndKeepsWordsIntact() {
            var original=ControlTerms.Current;bool mirror=ControlTerms.GaugeMirrored;
            try {
                ControlTerms.Current=ControlTerms.Emg;ControlTerms.GaugeMirrored=true;
                Assert.That(ControlTerms.Current.Lessons[0].Title,Is.EqualTo("Вверх"));
                Assert.That(ControlTerms.Current.Lessons[0].Channel,Is.EqualTo(ControlState.Up));
                Assert.That(ControlTerms.Current.Lessons[1].Title,Is.EqualTo("Вниз"));
                Assert.That(ControlTerms.Current.CleanAchievementText,Does.Contain("Пройди"));
                Assert.That(ControlTerms.Current.CoContractionChoices[1],Is.EqualTo("Приоритет правой колбы"));
                Assert.That(ControlTerms.HoldBand(1),Does.Contain("правую"));
            } finally {ControlTerms.Current=original;ControlTerms.GaugeMirrored=mirror;}
        }
        static System.Collections.Generic.IEnumerable<string> AllCopy(ControlTerms terms)
        {
            foreach (var field in typeof(ControlTerms).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (field.FieldType == typeof(string)) yield return (string)field.GetValue(terms) ?? "";
                else if (field.FieldType == typeof(string[]))
                    foreach (var text in (string[])field.GetValue(terms) ?? new string[0]) yield return text ?? "";
            }
            foreach (var l in terms.Lessons)
                yield return l.Title + l.Instruction + l.Hint + l.TouchHint + l.Praise + l.SecondInstruction + l.SecondHint;
        }

        [Test] public void SourceSelectsMatchingVocabulary_AndCalibration()
        {
            Assert.AreSame(ControlTerms.Emg, ControlTerms.For(SignalSourceKind.ChannelEmulator));
            Assert.AreSame(ControlTerms.Pattern, ControlTerms.For(SignalSourceKind.PatternStreamEmulator));
            Assert.IsTrue(ControlTerms.Emg.CalibrationApplies);
            Assert.IsFalse(ControlTerms.Pattern.CalibrationApplies);
            StringAssert.Contains("поворот", ControlTerms.Pattern.Both);
            StringAssert.Contains("кисть", ControlTerms.Pattern.BackHint);
        }

        [Test] public void TutorialSnapshotsLessons_AtLaunch()
        {
            var before = ControlTerms.Current;
            try
            {
                ControlTerms.Current = ControlTerms.Pattern;
                var runner = new TutorialRunner();
                ControlTerms.Current = ControlTerms.Emg;
                Assert.AreEqual("Вверх", runner.Lessons[0].Title);
                Assert.AreNotSame(ControlTerms.Pattern.Lessons, runner.Lessons);
                Assert.AreNotSame(ControlTerms.Pattern.Lessons[0], runner.Lessons[0]);
                StringAssert.Contains("Напряги",new TutorialRunner().Lessons[0].Instruction);
            }
            finally { ControlTerms.Current = before; }
        }

        [Test] public void CoachUsesCurrentVocabulary()
        {
            var before = ControlTerms.Current;
            try
            {
                ControlTerms.Current = ControlTerms.Pattern;
                Assert.AreEqual(ControlTerms.Pattern.CoachWarn, CoActivationCoach.TextFor(CoachCue.Warn));
                Assert.AreEqual(ControlTerms.Pattern.CoachTip, CoActivationCoach.TextFor(CoachCue.Tip));
            }
            finally { ControlTerms.Current = before; }
        }

        [Test] public void Praise_FormatsSeconds()
        {
            Assert.AreEqual("Росток долетел до кольца за 1,4 с.", ControlTerms.FormatPraise("Росток долетел до кольца за {t} с.", 1.42f));
        }
    }
}
