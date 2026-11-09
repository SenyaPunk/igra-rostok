using System.Collections;
using Rostok.Core;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.Gameplay
{
    public sealed partial class TutorialController
    {
        GameObject _trainingGrip, _trainingCapsule;
        LineRenderer _trainingGripProgress;
        Material _trainingGripBrass, _trainingGripMint, _trainingGripSeed;
        int _gripCaptionStage = -1, _storedTrainingSeeds;

        void ShowTrainingGrip()
        {
            _trainingGrip = new GameObject("TrainingGripSpot");
            _trainingGrip.transform.position = WorldPoint(_flight.X, _flight.Y - .85f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _trainingGripBrass = new Material(shader) { color = new Color(.58f, .43f, .22f) };
            _trainingGripMint = new Material(shader) { color = new Color(.42f, .94f, .68f) };
            _trainingGripSeed = new Material(shader) { color = new Color(.96f, .79f, .29f) };
            float groundY = -(_flight.Y - .85f);
            float supportTop = -.45f;
            float supportHeight = Mathf.Max(.1f, supportTop - groundY);
            TrainingPrimitive("pedestal-support", PrimitiveType.Cube,
                new Vector3(0, groundY + supportHeight * .5f, .1f), new Vector3(.18f, supportHeight, .18f), _trainingGripBrass);
            TrainingPrimitive("pedestal", PrimitiveType.Cylinder, new Vector3(0, -.34f, .08f), new Vector3(.62f, .11f, .62f), _trainingGripBrass);
            _trainingCapsule = TrainingPrimitive("capsule", PrimitiveType.Sphere, Vector3.zero, new Vector3(.32f, .42f, .3f), _trainingGripSeed);
            TrainingRing("halo", 1f, .44f, .025f, _trainingGripMint);
            _trainingGripProgress = TrainingRing("grip-progress", 0f, .5f, .045f, _trainingGripMint);
            _gripCaptionStage = 0;
        }

        GameObject TrainingPrimitive(string label, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = label; go.transform.SetParent(_trainingGrip.transform, false);
            go.transform.localPosition = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        LineRenderer TrainingRing(string label, float progress, float radius, float width, Material material)
        {
            var go = new GameObject(label); go.transform.SetParent(_trainingGrip.transform, false);
            var line = go.AddComponent<LineRenderer>(); line.useWorldSpace = false;
            line.sharedMaterial = material; line.startWidth = line.endWidth = width;
            line.numCapVertices = 4;
            SetTrainingRing(line, progress, radius);
            return line;
        }

        static void SetTrainingRing(LineRenderer line, float progress, float radius)
        {
            line.enabled = progress > .001f;
            int count = Mathf.Max(2, Mathf.CeilToInt(progress * 48f) + 1);
            line.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * 2f * progress * i / (count - 1) + Mathf.PI * .5f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, -.23f));
            }
        }

        void TickTrainingGrip(TutorialEvent tutorialEvent)
        {
            if (!_trainingGrip) return;
            int stage = _tutorial.GripCracked ? 2 : _tutorial.GripActive ? 1 : 0;
            if (stage != _gripCaptionStage)
            {
                _gripCaptionStage = stage;
                string instruction = stage == 2 ? ControlTerms.Current.GripCrackedHint : stage == 1 ? ControlTerms.Current.GripForceHint : _tutorial.Current.Instruction;
                _caption.Show(_tutorial.Index, _tutorial.Lessons.Count, _tutorial.Current.Title, instruction, _tutorial.Current.Id);
                if (stage == 1 && _ui.TouchInput) _ui.Gauges.ShowTouchSlide(ControlState.Down);
                if (stage == 2) RostokApp.Instance.Audio.Play("wall_bump", .4f);
            }
            _trainingCapsule.SetActive(!_tutorial.GripCracked && tutorialEvent != TutorialEvent.LessonCompleted);
            SetTrainingRing(_trainingGripProgress, _tutorial.GripActive ? _tutorial.GripProgress : _tutorial.GripEntryProgress, .5f);
            if (Robot)
            {
                Robot.SetReachTarget(_tutorial.GripActive ? (Vector3?)_trainingCapsule.transform.position : null, _tutorial.GripActive ? 1f : 0f);
                Robot.Grip(false);
            }
        }

        void TakeTrainingSeed()
        {
            _storedTrainingSeeds++;
            if (_trainingCapsule) _trainingCapsule.SetActive(false);
            if (_trainingGripProgress) _trainingGripProgress.enabled = false;
            if (Robot)
            {
                Robot.SetReachTarget(null, 0f);
                Robot.Grip(false);
            }
            RostokApp.Instance.Audio.Play("seed_chime");
        }

        IEnumerator DeliverTrainingSeeds()
        {
            if (!Robot || !_receiverSocket) yield break;
            int count = _storedTrainingSeeds; _storedTrainingSeeds = 0;
            var items = new GameObject[count];
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(.96f, .79f, .29f) };
            Vector3 from = Robot.transform.position, to = _receiverSocket.position;
            for (int i = 0; i < count; i++)
            {
                items[i] = GameObject.CreatePrimitive(PrimitiveType.Sphere); items[i].name = "Доставь семя в приёмник";
                items[i].transform.position = from; items[i].transform.localScale = Vector3.one * .16f;
                items[i].GetComponent<Renderer>().sharedMaterial = material;
                Destroy(items[i].GetComponent<Collider>());
            }
            float age = 0f;
            while (age < .8f + count * .08f)
            {
                age += Time.deltaTime;
                for (int i = 0; i < count; i++) if (items[i])
                {
                    float t = Mathf.Clamp01((age - i * .08f) / .8f);
                    items[i].transform.position = Vector3.Lerp(from, to, t);
                    items[i].transform.localScale = Vector3.one * Mathf.Lerp(.16f, .02f, t);
                    items[i].SetActive(t < 1f);
                }
                yield return null;
            }
            foreach (var item in items) if (item) Destroy(item);
            Destroy(material);
        }

        void ClearTrainingGrip()
        {
            if (_trainingGrip) Destroy(_trainingGrip);
            if (_trainingGripBrass) Destroy(_trainingGripBrass);
            if (_trainingGripMint) Destroy(_trainingGripMint);
            if (_trainingGripSeed) Destroy(_trainingGripSeed);
            _trainingGrip = _trainingCapsule = null; _trainingGripProgress = null;
            if (Robot) Robot.SetReachTarget(null, 0f);
        }

        void OnDestroy() { ClearTrainingGrip(); }
    }
}
