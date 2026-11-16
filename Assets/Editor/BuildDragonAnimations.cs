#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Строит клипы полёта Беззубика прямо по костям модели (в стиле «Toothless Flying», Fulonimation):
///  • Fly_Flap  — мощный взмах волной: плечо ведёт, локоть, предплечье, запястье и пальцы запаздывают,
///                на подъёме крыло подгибается назад, тело покачивается, хвост и плавники отвечают;
///  • Fly_Glide — планирование: крылья раскрыты с лёгким «V», кончики и плавники чуть колышутся;
///  • Fly_Dive  — пике: крылья полусложены и отведены назад, лапы прижаты, голова вперёд.
/// Оси движений берутся из самого скелета («вверх» — к спинным шипам, «назад» — к хвосту), поэтому
/// левое и правое крыло зеркалятся сами. Плюс Animator Controller с blend tree по параметру Flight:
/// -1 = пике, 0 = планирование, 1 = взмахи. Меню: Tools → Dragon Flight → Build Animations
/// (Build Level тоже вызывает этот шаг).
/// </summary>
public static class BuildDragonAnimations
{
    const string ModelPath = "Assets/Toothless2.0.fbx";
    const string OutDir = "Assets/Animations/Toothless";
    const string ControllerPath = OutDir + "/ToothlessFlight.controller";
    const int Fps = 30;

    // ---- Амплитуды (градусы). Меняйте и запускайте Build Animations заново ----
    const float FlapShoulder = 25f, FlapElbow = 11f, FlapForearm = 9f, FlapWrist = 6f, FlapFinger = 5f, FlapFingerTip = 4f;
    const float FlapFold = 14f;         // насколько крыло подгибается назад на подъёме
    const float FlapBob = 0.05f;        // покачивание тела, м
    const float GlideDihedral = 6f;     // «V» крыльев в планировании
    const float LegsTuck = 45f;         // лапы прижаты к телу в полёте

    static readonly string[] Fingers = { "WingBone1", "WingBone2", "WingBone3", "WingBone4", "WingBone5", "WingBone6" };
    static readonly string[] TailChain = { "Tail.1", "TailBendy.1", "TailBendy.002", "TailBendy.003", "Tail.3", "Tail.4", "Tail.007", "Tail.006", "Tail.005" };
    static readonly string[] TailFins = { "Fin1", "Fin2", "Fin3", "Fin4", "Fin5" };
    static readonly string[] Sides = { ".L", ".R" };

    // Направления тела в пространстве модели (вычисляются по скелету)
    static Vector3 _fwd, _up, _right;
    static Transform _root;
    static Dictionary<string, Transform> _bones;

    // Одна «операция» над костью: поворот вокруг оси, заданной в мире модели, на угол angle(t)
    class Op
    {
        public Transform bone;
        public Vector3 worldAxis;
        public Func<float, float> angle;   // t в секундах → градусы
    }
    class PosOp
    {
        public Transform bone;
        public Vector3 worldDir;
        public Func<float, float> offset;  // t → метры
    }

    [MenuItem("Tools/Dragon Flight/Build Animations")]
    public static void BuildMenu()
    {
        var ctrl = Build();
        if (ctrl == null) return;
        // Контроллер пересоздан: заново назначаем его дракону в открытой сцене
        foreach (var d in UnityEngine.Object.FindObjectsByType<DragonFlightAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var a = d.GetComponent<Animator>();
            Undo.RecordObject(a, "Dragon animator");
            a.runtimeAnimatorController = ctrl;
            EditorUtility.SetDirty(a);
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
    }

    /// <summary>Строит клипы и контроллер. Возвращает контроллер или null, если модели нет.</summary>
    public static AnimatorController Build()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null)
        {
            Debug.LogError($"[Dragon Anim] Нет модели {ModelPath}");
            return null;
        }
        _root = model.transform;
        _bones = new Dictionary<string, Transform>();
        foreach (var t in _root.GetComponentsInChildren<Transform>(true))
            if (!_bones.ContainsKey(t.name)) _bones[t.name] = t;

        if (!ComputeBodyAxes())
        {
            Debug.LogError("[Dragon Anim] Не нашла кости головы/хвоста/крыльев — проверьте имена костей.");
            return null;
        }

        EnsureFolder(OutDir);
        var flap = MakeClip("Fly_Flap", 1.1f, FlapOps, FlapPos);
        var glide = MakeClip("Fly_Glide", 2.4f, GlideOps, null);
        var dive = MakeClip("Fly_Dive", 0.8f, DiveOps, null);

        AssetDatabase.DeleteAsset(ControllerPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Flight", AnimatorControllerParameterType.Float);
        ctrl.CreateBlendTreeInController("Fly", out var tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Flight";
        tree.useAutomaticThresholds = false;
        tree.AddChild(dive, -1f);
        tree.AddChild(glide, 0f);
        tree.AddChild(flap, 1f);
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[Dragon Anim] Клипы Fly_Flap / Fly_Glide / Fly_Dive и ToothlessFlight.controller готовы.");
        return ctrl;
    }

    // ---------------- Позы ----------------

    static float W(float phase) => Mathf.Sin(phase);   // базовая волна

    static void FlapOps(List<Op> ops, float len)
    {
        float P(float t) => t / len * Mathf.PI * 2f;     // фаза одного взмаха за клип
        foreach (var s in Sides)
        {
            // Крыло: волна от плеча к кончикам (каждая следующая кость запаздывает)
            Raise(ops, "WingShoulder" + s, t => 5f + FlapShoulder * W(P(t)));
            Sweep(ops, "WingShoulder" + s, t => -6f * Mathf.Cos(P(t)));                       // вперёд на взмахе вниз
            Raise(ops, "WingElbow" + s, t => FlapElbow * W(P(t) - 0.5f));
            Raise(ops, "WingForeArm" + s, t => FlapForearm * W(P(t) - 0.9f));
            Sweep(ops, "WingForeArm" + s, t => FlapFold * Mathf.Max(0f, Mathf.Cos(P(t) - 0.6f))); // подгибается на подъёме
            Raise(ops, "WingWrist" + s, t => FlapWrist * W(P(t) - 1.3f));
            Sweep(ops, "WingWrist" + s, t => FlapFold * 0.6f * Mathf.Max(0f, Mathf.Cos(P(t) - 0.9f)));
            for (int f = 0; f < Fingers.Length; f++)
            {
                float lag = 1.7f + f * 0.08f;
                Raise(ops, Fingers[f] + s, t => FlapFinger * W(P(t) - lag));
                foreach (var tip in Children(Fingers[f] + s))
                    Raise(ops, tip, t => FlapFingerTip * W(P(t) - lag - 0.4f));
            }
            Legs(ops, s, LegsTuck);
            Ears(ops, s, t => -10f + 3f * Mathf.Sin(P(t) * 2f));
        }
        // Голова гасит качку, хвост и плавники отвечают на взмах
        Raise(ops, "HeadControl.1", t => 3f * Mathf.Sin(P(t) - 0.6f));
        TailWave(ops, t => P(t), 4f, 7f);
    }

    static void FlapPos(List<PosOp> ops, float len)
    {
        // Тело приподнимается на взмахе вниз
        if (_bones.TryGetValue("MainController.1", out var b))
            ops.Add(new PosOp { bone = b, worldDir = _up, offset = t => -FlapBob * Mathf.Sin(t / len * Mathf.PI * 2f - 0.6f) });
    }

    static void GlideOps(List<Op> ops, float len)
    {
        float P(float t) => t / len * Mathf.PI * 2f;
        foreach (var s in Sides)
        {
            Raise(ops, "WingShoulder" + s, t => GlideDihedral + 2f * W(P(t)));
            Raise(ops, "WingForeArm" + s, t => -3f + 1.5f * W(P(t) - 0.6f));
            Raise(ops, "WingWrist" + s, t => 2f * W(P(t) - 1.1f));
            for (int f = 0; f < Fingers.Length; f++)
            {
                int ff = f;
                Raise(ops, Fingers[f] + s, t => 1.5f * W(P(t) * 2f - 1.5f - ff * 0.3f));
                foreach (var tip in Children(Fingers[f] + s))
                    Raise(ops, tip, t => 2f * W(P(t) * 2f - 2f - ff * 0.3f));
            }
            Legs(ops, s, LegsTuck);
            Ears(ops, s, t => -10f + 2f * Mathf.Sin(P(t) * 3f));
        }
        TailWave(ops, t => P(t), 2.5f, 4f);
    }

    static void DiveOps(List<Op> ops, float len)
    {
        float P(float t) => t / len * Mathf.PI * 2f;
        foreach (var s in Sides)
        {
            // Крылья полусложены и отведены назад, перепонка дрожит от ветра
            Raise(ops, "WingShoulder" + s, t => 14f);
            Sweep(ops, "WingShoulder" + s, t => 28f);
            Sweep(ops, "WingElbow" + s, t => 18f);
            Raise(ops, "WingElbow" + s, t => -8f);
            Sweep(ops, "WingForeArm" + s, t => 50f);
            Raise(ops, "WingForeArm" + s, t => -10f);
            Sweep(ops, "WingWrist" + s, t => 35f);
            for (int f = 0; f < Fingers.Length; f++)
            {
                int ff = f;
                Sweep(ops, Fingers[f] + s, t => 6f + ff * 3f);
                Raise(ops, Fingers[f] + s, t => 1.5f * Mathf.Sin(P(t) * 3f + ff));
            }
            Legs(ops, s, LegsTuck + 15f);
            Ears(ops, s, t => -20f + 2f * Mathf.Sin(P(t) * 4f));
        }
        Raise(ops, "HeadControl.1", t => -8f);
        TailWave(ops, t => P(t) * 2f, 1.5f, 6f);
    }

    static void TailWave(List<Op> ops, Func<float, float> phase, float tailAmp, float finAmp)
    {
        for (int i = 0; i < TailChain.Length; i++)
        {
            int ii = i;
            Raise(ops, TailChain[i], t => tailAmp * Mathf.Sin(phase(t) - 1f - ii * 0.55f));
        }
        for (int i = 0; i < TailFins.Length; i++)
            foreach (var s in Sides)
            {
                int ii = i;
                Raise(ops, TailFins[i] + s, t => finAmp * Mathf.Sin(phase(t) * 2f - ii * 0.7f));
            }
    }

    static void Legs(List<Op> ops, string s, float tuck)
    {
        Sweep(ops, "Thigh" + s, t => tuck);
        Sweep(ops, "Knee" + s, t => tuck * 0.5f);
        Sweep(ops, "Shoulder" + s, t => tuck * 0.8f);
        Sweep(ops, "Elbow" + s, t => tuck * 0.5f);
    }

    static void Ears(List<Op> ops, string s, Func<float, float> a)
    {
        Raise(ops, "Ear" + s, a);
        Raise(ops, "SideEar1" + s, a);
    }

    // ---------------- Механика ----------------

    /// <summary>Поднять кость (кончик к спине) на угол.</summary>
    static void Raise(List<Op> ops, string bone, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(bone, out var b)) return;
        var d = Dir(b);
        var axis = Vector3.Cross(d, _up);
        if (axis.sqrMagnitude < 1e-4f) axis = Vector3.Cross(d, _fwd);   // кость смотрит вверх/вниз
        ops.Add(new Op { bone = b, worldAxis = axis.normalized, angle = angle });
    }

    /// <summary>Отвести кость назад, к хвосту.</summary>
    static void Sweep(List<Op> ops, string bone, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(bone, out var b)) return;
        var d = Dir(b);
        var axis = Vector3.Cross(d, -_fwd);
        if (axis.sqrMagnitude < 1e-4f) axis = Vector3.Cross(d, _up);    // кость и так смотрит назад
        ops.Add(new Op { bone = b, worldAxis = axis.normalized, angle = angle });
    }

    static IEnumerable<string> Children(string bone)
    {
        if (!_bones.TryGetValue(bone, out var b)) yield break;
        var t = b;
        while (t.childCount > 0)
        {
            t = t.GetChild(0);
            yield return t.name;
        }
    }

    /// <summary>Направление кости: к первому дочернему суставу (или как у родителя для концевых).</summary>
    static Vector3 Dir(Transform b)
    {
        for (int i = 0; i < b.childCount; i++)
        {
            var d = b.GetChild(i).position - b.position;
            if (d.sqrMagnitude > 1e-6f) return d.normalized;
        }
        return b.parent != null && b.parent != _root ? Dir(b.parent) : _fwd;
    }

    static bool ComputeBodyAxes()
    {
        if (!_bones.TryGetValue("Head.1", out var head) || !_bones.TryGetValue("TailStart.1", out var tail) ||
            !_bones.TryGetValue("WingWrist.L", out var wl) || !_bones.TryGetValue("WingWrist.R", out var wr))
            return false;
        _fwd = (head.position - tail.position).normalized;
        _right = (wr.position - wl.position).normalized;
        _up = Vector3.Cross(_fwd, _right).normalized;
        // «Вверх» должен смотреть к спинным шипам
        if (_bones.TryGetValue("SpinesHWGlow.1", out var spines) && _bones.TryGetValue("BodyController.1", out var body) &&
            Vector3.Dot(spines.position - body.position, _up) < 0f)
        {
            _up = -_up;
            _right = -_right;
        }
        // Выпрямляем fwd перпендикулярно up
        _fwd = Vector3.ProjectOnPlane(_fwd, _up).normalized;
        return true;
    }

    static AnimationClip MakeClip(string name, float length, Action<List<Op>, float> buildOps, Action<List<PosOp>, float> buildPos)
    {
        var ops = new List<Op>();
        buildOps(ops, length);
        var posOps = new List<PosOp>();
        buildPos?.Invoke(posOps, length);

        var clip = new AnimationClip { name = name, frameRate = Fps };
        int frames = Mathf.RoundToInt(length * Fps);

        var byBone = new Dictionary<Transform, List<Op>>();
        foreach (var op in ops)
        {
            if (!byBone.TryGetValue(op.bone, out var list)) byBone[op.bone] = list = new List<Op>();
            list.Add(op);
        }

        foreach (var kv in byBone)
        {
            var bone = kv.Key;
            string path = AnimationUtility.CalculateTransformPath(bone, _root);
            var restLocal = bone.localRotation;
            var restWorldInv = Quaternion.Inverse(bone.rotation);
            var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve(); var cw = new AnimationCurve();
            Quaternion prev = restLocal;
            for (int f = 0; f <= frames; f++)
            {
                float t = f / (float)Fps;
                float tt = f == frames ? 0f : t;               // последний кадр = первому: бесшовная петля
                var q = restLocal;
                foreach (var op in kv.Value)
                {
                    // ось задана в мире модели в покое → переводим в локальные оси самой кости
                    var localAxis = restWorldInv * op.worldAxis;
                    q *= Quaternion.AngleAxis(op.angle(tt), localAxis);
                }
                if (Quaternion.Dot(prev, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                prev = q;
                cx.AddKey(t, q.x); cy.AddKey(t, q.y); cz.AddKey(t, q.z); cw.AddKey(t, q.w);
            }
            SetCurve(clip, path, "m_LocalRotation.x", cx);
            SetCurve(clip, path, "m_LocalRotation.y", cy);
            SetCurve(clip, path, "m_LocalRotation.z", cz);
            SetCurve(clip, path, "m_LocalRotation.w", cw);
        }

        foreach (var po in posOps)
        {
            string path = AnimationUtility.CalculateTransformPath(po.bone, _root);
            var restPos = po.bone.localPosition;
            // InverseTransformVector учитывает масштаб родителя (у арматуры из FBX он бывает 0.01 или 100)
            var localDir = po.bone.parent != null ? po.bone.parent.InverseTransformVector(po.worldDir) : po.worldDir;
            var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve();
            for (int f = 0; f <= frames; f++)
            {
                float t = f / (float)Fps;
                float tt = f == frames ? 0f : t;
                var p = restPos + localDir * po.offset(tt);
                cx.AddKey(t, p.x); cy.AddKey(t, p.y); cz.AddKey(t, p.z);
            }
            SetCurve(clip, path, "m_LocalPosition.x", cx);
            SetCurve(clip, path, "m_LocalPosition.y", cy);
            SetCurve(clip, path, "m_LocalPosition.z", cz);
        }

        clip.EnsureQuaternionContinuity();
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        string assetPath = $"{OutDir}/{name}.anim";
        AssetDatabase.DeleteAsset(assetPath);
        AssetDatabase.CreateAsset(clip, assetPath);
        return clip;
    }

    static void SetCurve(AnimationClip clip, string path, string prop, AnimationCurve curve)
    {
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
        }
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), prop), curve);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
#endif
