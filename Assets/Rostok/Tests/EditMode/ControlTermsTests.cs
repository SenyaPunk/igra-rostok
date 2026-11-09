using NUnit.Framework;
using Rostok.Core;

namespace Rostok.Tests
{
    public class ControlTermsTests
    {
        [Test] public void BothVocabularies_HaveSevenMatchingLessons()
        {
            foreach (var t in new[] { ControlTerms.Emg, ControlTerms.Pattern })
            {
                Assert.AreEqual(7, t.Lessons.Count);
                for (int i = 0; i < 7; i++)
                {
                    Assert.AreEqual(ControlTerms.Emg.Lessons[i].Kind, t.Lessons[i].Kind);
                    Assert.IsFalse(string.IsNullOrEmpty(t.Lessons[i].Instruction));
                    Assert.IsFalse(string.IsNullOrEmpty(t.Lessons[i].Praise));
                }
            }
        }

        [Test] public void PatternTexts_DoNotMentionMuscles()
        {
            foreach (var field in typeof(ControlTerms).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                if (field.FieldType == typeof(string)) StringAssert.DoesNotContain("мышц", ((string)field.GetValue(ControlTerms.Pattern) ?? "").ToLowerInvariant(), field.Name);
            foreach (var l in ControlTerms.Pattern.Lessons)
                StringAssert.DoesNotContain("мышц", (l.Instruction + l.Hint + l.TouchHint + l.Praise).ToLowerInvariant(), l.Id);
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
                Assert.AreEqual("Два жеста", runner.Lessons[0].Title);
                Assert.AreNotSame(ControlTerms.Pattern.Lessons, runner.Lessons);
                Assert.AreNotSame(ControlTerms.Pattern.Lessons[0], runner.Lessons[0]);
                Assert.AreEqual("Две мышцы", new TutorialRunner().Lessons[0].Title);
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
