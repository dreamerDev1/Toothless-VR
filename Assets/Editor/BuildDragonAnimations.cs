#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools → Dragon Flight → Build Animations.
// Создаёт ключевые анимации полёта на костях рига Беззубика и Animator Controller:
//   Fly_Flap  — взмахи, Fly_Glide — планирование, Fly_Dive — пике.
// Blend tree по параметру Flight: -1 пике, 0 планирование, 1 взмахи.
// Второй слой Mouth (маска только на челюсть): рот иногда приоткрывается.
// Третий слой Blink (маска только на веки): Беззубик моргает.
// После создания клипы можно править вручную в окне Animation, но повторный запуск их перезапишет.
public static class BuildDragonAnimations
{
    const string ModelPath = "Assets/Toothless2.0.fbx";
    const string OutDir = "Assets/Animations/Toothless";
    const string ControllerPath = OutDir + "/ToothlessFlight.controller";
    const string MouthMaskPath = OutDir + "/MouthMask.mask";
    const string BlinkMaskPath = OutDir + "/BlinkMask.mask";
    const int KeysPerClip = 12;

    // Амплитуды, градусы
    const float FlapShoulder = 25f, FlapElbow = 11f, FlapForearm = 9f, FlapWrist = 6f, FlapFinger = 5f, FlapFingerTip = 4f;
    const float FlapFold = 14f;       // крыло подгибается назад на подъёме
    const float FlapBob = 0.05f;      // м, покачивание тела
    const float GlideDihedral = 6f;   // крылья буквой V
    const float LegsTuck = 55f;       // задние лапы отведены назад
    const float FrontTuck = 56f;      // передние лапы поджаты под грудь
    const float HindToePoint = 90f;   // носки ступней назад
    const float FrontToePoint = 50f;
    const float MouthClosed = 12f;    // в исходной позе рот открыт: поворот нижней челюсти, чтобы закрыть
    const float MouthOpen = 4f;
    const float UpperLidClose = 85f;  // подобрано по снимкам: глаз закрыт, бровь не мнётся
    const float LowerLidClose = 75f;

    static readonly string[] Sides = { ".L", ".R" };
    static readonly string[] Fingers = { "WingBone1", "WingBone2", "WingBone3", "WingBone4", "WingBone5", "WingBone6" };
    static readonly string[] TailChain = { "Tail.1", "TailBendy.1", "TailBendy.002", "TailBendy.003", "Tail.3", "Tail.4", "Tail.007", "Tail.006", "Tail.005" };
    static readonly string[] TailFins = { "Fin1", "Fin2", "Fin3", "Fin4", "Fin5" };

    // Оси тела модели: вперёд (к голове), вверх (к спинным шипам), влево
    static Vector3 _forward, _up, _left;
    static Transform _root;
    static Dictionary<string, Transform> _bones;

    // Поворот одной кости вокруг оси (в осях модели) на угол, зависящий от времени
    class BoneRotation
    {
        public Transform bone;
        public Vector3 axis;
        public Func<float, float> angle;   // время, с -> градусы
    }

    class BoneMove
    {
        public Transform bone;
        public Vector3 direction;
        public Func<float, float> offset;  // время, с -> метры
    }

    [MenuItem("Tools/Dragon Flight/Build Animations")]
    public static void BuildMenu()
    {
        AnimatorController controller = Build();
        if (controller == null) return;

        foreach (var dragon in UnityEngine.Object.FindObjectsByType<DragonFlightAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var animator = dragon.GetComponent<Animator>();
            Undo.RecordObject(animator, "Dragon animator");
            animator.runtimeAnimatorController = controller;
            EditorUtility.SetDirty(animator);
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
    }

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

        if (!FindBodyAxes())
        {
            Debug.LogError("[Dragon Anim] Не найдены кости головы, хвоста или крыльев");
            return null;
        }

        EnsureFolder(OutDir);
        var flap = MakeClip("Fly_Flap", 1.1f, KeysPerClip, true, FlapPose, FlapBodyMove);
        var glide = MakeClip("Fly_Glide", 2.4f, KeysPerClip, true, GlidePose, null);
        var dive = MakeClip("Fly_Dive", 1.0f, KeysPerClip, true, DivePose, null);
        var mouth = MakeClip("Mouth", 6f, 24, false, MouthPose, null);
        var blink = MakeClip("Blink", 5f, 100, false, BlinkPose, null);

        AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Flight", AnimatorControllerParameterType.Float);
        controller.CreateBlendTreeInController("Fly", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Flight";
        tree.useAutomaticThresholds = false;
        tree.AddChild(dive, -1f);
        tree.AddChild(glide, 0f);
        tree.AddChild(flap, 1f);

        controller.AddLayer("Mouth");
        controller.AddLayer("Blink");
        var layers = controller.layers;
        layers[1].defaultWeight = 1f;
        layers[1].avatarMask = MakeMask(MouthMaskPath, "Jaw");
        layers[2].defaultWeight = 1f;
        layers[2].avatarMask = MakeMask(BlinkMaskPath, "Lid");
        controller.layers = layers;
        controller.layers[1].stateMachine.AddState("Mouth").motion = mouth;
        controller.layers[2].stateMachine.AddState("Blink").motion = blink;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[Dragon Anim] Клипы Fly_Flap, Fly_Glide, Fly_Dive и ToothlessFlight.controller готовы");
        return controller;
    }

    // ---------- Позы ----------

    static float Phase(float t, float length) => t / length * Mathf.PI * 2f;

    // Взмах идёт волной: плечо ведёт, следующие кости крыла запаздывают
    static void FlapPose(List<BoneRotation> list, float length)
    {
        float P(float t) => Phase(t, length);
        foreach (var s in Sides)
        {
            Raise(list, "WingShoulder" + s, t => 5f + FlapShoulder * Mathf.Sin(P(t)));
            Sweep(list, "WingShoulder" + s, t => -6f * Mathf.Cos(P(t)));
            Raise(list, "WingElbow" + s, t => FlapElbow * Mathf.Sin(P(t) - 0.5f));
            Raise(list, "WingForeArm" + s, t => FlapForearm * Mathf.Sin(P(t) - 0.9f));
            Sweep(list, "WingForeArm" + s, t => FlapFold * Mathf.Max(0f, Mathf.Cos(P(t) - 0.6f)));
            Raise(list, "WingWrist" + s, t => FlapWrist * Mathf.Sin(P(t) - 1.3f));
            Sweep(list, "WingWrist" + s, t => FlapFold * 0.6f * Mathf.Max(0f, Mathf.Cos(P(t) - 0.9f)));
            for (int f = 0; f < Fingers.Length; f++)
            {
                float lag = 1.7f + f * 0.08f;
                Raise(list, Fingers[f] + s, t => FlapFinger * Mathf.Sin(P(t) - lag));
                foreach (var tip in ChildChain(Fingers[f] + s))
                    Raise(list, tip, t => FlapFingerTip * Mathf.Sin(P(t) - lag - 0.4f));
            }
            Legs(list, s, LegsTuck, t => 4f * Mathf.Sin(P(t) - 1.2f));
            Ears(list, s, t => -10f + 3f * Mathf.Sin(P(t) * 2f));
        }
        Raise(list, "HeadControl.1", t => 3f * Mathf.Sin(P(t) - 0.6f));
        TailWave(list, P, 4f, 7f);
    }

    static void FlapBodyMove(List<BoneMove> list, float length)
    {
        if (_bones.TryGetValue("MainController.1", out Transform body))
            list.Add(new BoneMove { bone = body, direction = _up, offset = t => -FlapBob * Mathf.Sin(Phase(t, length) - 0.6f) });
    }

    static void GlidePose(List<BoneRotation> list, float length)
    {
        float P(float t) => Phase(t, length);
        foreach (var s in Sides)
        {
            Raise(list, "WingShoulder" + s, t => GlideDihedral + 2f * Mathf.Sin(P(t)));
            Raise(list, "WingForeArm" + s, t => -3f + 1.5f * Mathf.Sin(P(t) - 0.6f));
            Raise(list, "WingWrist" + s, t => 2f * Mathf.Sin(P(t) - 1.1f));
            for (int f = 0; f < Fingers.Length; f++)
            {
                float lag = f * 0.3f;
                Raise(list, Fingers[f] + s, t => 1.5f * Mathf.Sin(P(t) * 2f - 1.5f - lag));
                foreach (var tip in ChildChain(Fingers[f] + s))
                    Raise(list, tip, t => 2f * Mathf.Sin(P(t) * 2f - 2f - lag));
            }
            Legs(list, s, LegsTuck, t => 1.5f * Mathf.Sin(P(t)));
            Ears(list, s, t => -10f + 2f * Mathf.Sin(P(t) * 3f));
        }
        TailWave(list, P, 2.5f, 4f);
    }

    // Пике как в фильме: крылья раскрыты и натянуты, отведены назад стреловидно и чуть подняты
    static void DivePose(List<BoneRotation> list, float length)
    {
        float P(float t) => Phase(t, length);
        foreach (var s in Sides)
        {
            Raise(list, "WingShoulder" + s, t => 12f);
            Sweep(list, "WingShoulder" + s, t => 24f);
            Sweep(list, "WingElbow" + s, t => 6f);
            Raise(list, "WingForeArm" + s, t => 2f);
            Sweep(list, "WingForeArm" + s, t => 10f);
            Sweep(list, "WingWrist" + s, t => 6f);
            for (int f = 0; f < Fingers.Length; f++)
            {
                float lag = f * 0.6f;
                float fold = 2f + f * 1.5f;
                Sweep(list, Fingers[f] + s, t => fold);
                Raise(list, Fingers[f] + s, t => 1.2f * Mathf.Sin(P(t) * 2f + lag));   // перепонка дрожит от ветра
            }
            Legs(list, s, LegsTuck + 15f, t => 1f * Mathf.Sin(P(t) * 2f));
            Ears(list, s, t => -20f + 2f * Mathf.Sin(P(t) * 2f));
        }
        Raise(list, "HeadControl.1", t => -8f);
        TailWave(list, P, 1.5f, 5f);
    }

    static void TailWave(List<BoneRotation> list, Func<float, float> phase, float tailAmplitude, float finAmplitude)
    {
        for (int i = 0; i < TailChain.Length; i++)
        {
            float lag = 1f + i * 0.55f;
            Raise(list, TailChain[i], t => tailAmplitude * Mathf.Sin(phase(t) - lag));
        }
        for (int i = 0; i < TailFins.Length; i++)
        {
            float lag = i * 0.7f;
            foreach (var s in Sides)
                Raise(list, TailFins[i] + s, t => finAmplitude * Mathf.Sin(phase(t) * 2f - lag));
        }
    }

    // Лапы как в мультфильме: задние отведены назад и расслаблены, передние поджаты под грудь
    static void Legs(List<BoneRotation> list, string side, float hindTuck, Func<float, float> sway)
    {
        Sweep(list, "Thigh" + side, t => hindTuck + sway(t));
        Sweep(list, "Knee" + side, t => 10f);
        Sweep(list, "Shin" + side, t => 5f);
        Sweep(list, "Shoulder" + side, t => FrontTuck + sway(t));
        Sweep(list, "Elbow" + side, t => 25f);
        Sweep(list, "ForeArm" + side, t => 15f);
    }

    // Рот закрыт, за 6 секунд два раза приоткрывается. Нижняя челюсть в риге — BendyJaw.1
    static void MouthPose(List<BoneRotation> list, float length)
    {
        Pitch(list, "BendyJaw.1", t => Mathf.Lerp(MouthClosed, MouthOpen, Bump(t, 2.5f, 0.6f) + 0.6f * Bump(t, 5f, 0.35f)));
    }

    // Моргание: за 5 секунд одно быстрое моргание и одно двойное.
    // Веки поворачиваются вокруг линии между уголками глаза (по координатам рига из Blender).
    static void BlinkPose(List<BoneRotation> list, float length)
    {
        Func<float, float> closed = t => Bump(t, 1.2f, 0.13f) + Bump(t, 3.6f, 0.12f) + Bump(t, 3.95f, 0.12f);
        foreach (var s in Sides)
        {
            float side = s == ".L" ? 1f : -1f;
            Vector3 upperAxis = (-side * 0.098f * _left + 0.053f * _forward - 0.019f * _up).normalized;
            Vector3 lowerAxis = (-side * 0.110f * _left + 0.056f * _forward - 0.028f * _up).normalized;
            Lid(list, "Lid2" + s, "Lid1" + s, upperAxis, true, t => UpperLidClose * closed(t));
            Lid(list, "Lid3" + s, "Lid4" + s, lowerAxis, false, t => LowerLidClose * closed(t));
        }
    }

    // Повернуть веко вокруг оси так, чтобы его середина шла вниз (верхнее) или вверх (нижнее)
    static void Lid(List<BoneRotation> list, string lidBone, string middleBone, Vector3 axis, bool moveDown, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(lidBone, out Transform lid) || !_bones.TryGetValue(middleBone, out Transform middle)) return;
        Vector3 offset = middle.position - lid.position;
        Vector3 moved = Quaternion.AngleAxis(10f, axis) * offset - offset;
        bool goesDown = Vector3.Dot(moved, _up) < 0f;
        list.Add(new BoneRotation { bone = lid, axis = goesDown == moveDown ? axis : -axis, angle = angle });
    }

    // Плавный горб: 1 в центре, 0 дальше halfWidth секунд
    static float Bump(float t, float center, float halfWidth)
    {
        float x = Mathf.Abs(t - center) / halfWidth;
        return x >= 1f ? 0f : 0.5f * (1f + Mathf.Cos(x * Mathf.PI));
    }

    static void Ears(List<BoneRotation> list, string side, Func<float, float> angle)
    {
        Raise(list, "Ear" + side, angle);
        Raise(list, "SideEar1" + side, angle);
    }

    // ---------- Повороты костей ----------

    // Поднять кость: её конец идёт вверх, к спине
    static void Raise(List<BoneRotation> list, string boneName, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(boneName, out Transform bone)) return;
        Vector3 dir = BoneDirection(bone);
        Vector3 axis = Vector3.Cross(dir, _up);
        if (axis.sqrMagnitude < 1e-4f) axis = Vector3.Cross(dir, _forward);
        list.Add(new BoneRotation { bone = bone, axis = axis.normalized, angle = angle });
    }

    // Отвести кость назад, к хвосту
    static void Sweep(List<BoneRotation> list, string boneName, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(boneName, out Transform bone)) return;
        Vector3 dir = BoneDirection(bone);
        Vector3 axis = Vector3.Cross(dir, -_forward);
        if (axis.sqrMagnitude < 1e-4f) axis = Vector3.Cross(dir, _up);
        list.Add(new BoneRotation { bone = bone, axis = axis.normalized, angle = angle });
    }

    // Повернуть кость вокруг поперечной оси тела (для челюсти: плюс — закрыть рот)
    static void Pitch(List<BoneRotation> list, string boneName, Func<float, float> angle)
    {
        if (!_bones.TryGetValue(boneName, out Transform bone)) return;
        list.Add(new BoneRotation { bone = bone, axis = _left, angle = angle });
    }

    // Направление кости — к её дочернему суставу
    static Vector3 BoneDirection(Transform bone)
    {
        for (int i = 0; i < bone.childCount; i++)
        {
            Vector3 d = bone.GetChild(i).position - bone.position;
            if (d.sqrMagnitude > 1e-6f) return d.normalized;
        }
        return bone.parent != null && bone.parent != _root ? BoneDirection(bone.parent) : _forward;
    }

    static IEnumerable<string> ChildChain(string boneName)
    {
        if (!_bones.TryGetValue(boneName, out Transform t)) yield break;
        while (t.childCount > 0)
        {
            t = t.GetChild(0);
            yield return t.name;
        }
    }

    static bool FindBodyAxes()
    {
        if (!_bones.TryGetValue("Head.1", out Transform head) || !_bones.TryGetValue("TailStart.1", out Transform tail) ||
            !_bones.TryGetValue("WingWrist.L", out Transform wingL) || !_bones.TryGetValue("WingWrist.R", out Transform wingR))
            return false;

        _forward = (head.position - tail.position).normalized;
        Vector3 right = (wingR.position - wingL.position).normalized;
        _left = -right;
        _up = Vector3.Cross(_forward, right).normalized;

        if (_bones.TryGetValue("SpinesHWGlow.1", out Transform spines) && _bones.TryGetValue("BodyController.1", out Transform body) &&
            Vector3.Dot(spines.position - body.position, _up) < 0f)
            _up = -_up;

        _forward = Vector3.ProjectOnPlane(_forward, _up).normalized;
        return true;
    }

    // ---------- Сборка клипа ----------

    static AnimationClip MakeClip(string name, float length, int keyCount, bool attachFeet,
                                  Action<List<BoneRotation>, float> pose, Action<List<BoneMove>, float> bodyMove)
    {
        var rotations = new List<BoneRotation>();
        pose(rotations, length);
        var moves = new List<BoneMove>();
        bodyMove?.Invoke(moves, length);

        var clip = new AnimationClip { name = name, frameRate = 30 };

        var byBone = new Dictionary<Transform, List<BoneRotation>>();
        foreach (var r in rotations)
        {
            if (!byBone.ContainsKey(r.bone)) byBone[r.bone] = new List<BoneRotation>();
            byBone[r.bone].Add(r);
        }

        var posed = new Dictionary<Transform, Quaternion[]>();
        foreach (var pair in byBone)
        {
            Transform bone = pair.Key;
            Quaternion restInverse = Quaternion.Inverse(bone.rotation);
            var keys = new Quaternion[keyCount];
            for (int k = 0; k < keyCount; k++)
            {
                float t = length * k / keyCount;
                Quaternion q = bone.localRotation;
                foreach (var r in pair.Value)
                    q *= Quaternion.AngleAxis(r.angle(t), restInverse * r.axis);   // ось модели -> ось кости
                keys[k] = q;
            }
            posed[bone] = keys;
            WriteRotation(clip, bone, keys, length);
        }

        if (attachFeet)
        {
            foreach (var s in Sides)
            {
                AttachFoot(clip, posed, "Shin" + s, "BFootControl" + s, "BFoot" + s, HindToePoint, length, keyCount);
                AttachFoot(clip, posed, "ForeArm" + s, "FFootControl" + s, "FFoot" + s, FrontToePoint, length, keyCount);
            }
            AddTeethRetract(clip, length);
        }

        foreach (var m in moves)
        {
            Vector3 rest = m.bone.localPosition;
            Vector3 localDir = m.bone.parent != null ? m.bone.parent.InverseTransformVector(m.direction) : m.direction;
            var positions = new Vector3[keyCount];
            for (int k = 0; k < keyCount; k++)
                positions[k] = rest + localDir * m.offset(length * k / keyCount);
            WritePosition(clip, m.bone, positions, length);
        }

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        string assetPath = $"{OutDir}/{name}.anim";
        AssetDatabase.DeleteAsset(assetPath);
        AssetDatabase.CreateAsset(clip, assetPath);
        return clip;
    }

    // Ступни в риге стоят на отдельных контроллерах (в Blender их тянул IK, в Unity IK нет).
    // Ставим контроллер ступни туда, где оказался конец лапы, и разворачиваем носком назад.
    static void AttachFoot(AnimationClip clip, Dictionary<Transform, Quaternion[]> posed,
                           string legEnd, string footControl, string footBone, float toePoint, float length, int keyCount)
    {
        if (!_bones.TryGetValue(legEnd, out Transform leg) || !_bones.TryGetValue(footControl, out Transform control) ||
            !_bones.TryGetValue(footBone, out Transform foot))
            return;

        Matrix4x4 footOnLeg = leg.worldToLocalMatrix * control.localToWorldMatrix;
        Matrix4x4 parentInverse = control.parent.worldToLocalMatrix;
        Quaternion parentInverseRotation = Quaternion.Inverse(control.parent.rotation);
        Vector3 toeRest = Quaternion.Inverse(control.rotation) * BoneDirection(foot);

        var positions = new Vector3[keyCount];
        var rotations = new Quaternion[keyCount];
        for (int k = 0; k < keyCount; k++)
        {
            Matrix4x4 footWorld = PosedWorld(leg, posed, k) * footOnLeg;
            Quaternion rotation = footWorld.rotation;

            Vector3 toe = rotation * toeRest;
            Vector3 axis = Vector3.Cross(toe, -_forward);
            float angle = Mathf.Min(toePoint, Vector3.Angle(toe, -_forward));
            if (axis.sqrMagnitude > 1e-6f) rotation = Quaternion.AngleAxis(angle, axis.normalized) * rotation;

            positions[k] = parentInverse.MultiplyPoint3x4(footWorld.GetColumn(3));
            rotations[k] = parentInverseRotation * rotation;
        }
        WritePosition(clip, control, positions, length);
        WriteRotation(clip, control, rotations, length);
    }

    // Положение кости в позе ключа k (родители тоже в позе, если у них есть анимация)
    static Matrix4x4 PosedWorld(Transform bone, Dictionary<Transform, Quaternion[]> posed, int k)
    {
        Quaternion rotation = posed.TryGetValue(bone, out Quaternion[] keys) ? keys[k] : bone.localRotation;
        Matrix4x4 local = Matrix4x4.TRS(bone.localPosition, rotation, bone.localScale);
        return bone.parent == null ? local : PosedWorld(bone.parent, posed, k) * local;
    }

    // Зубы убраны, как у Беззубика (шейп-ключ TeethRetract на меше Teeth)
    static void AddTeethRetract(AnimationClip clip, float length)
    {
        if (!_bones.TryGetValue("Teeth", out Transform teeth)) return;
        string path = AnimationUtility.CalculateTransformPath(teeth, _root);
        var binding = EditorCurveBinding.FloatCurve(path, typeof(SkinnedMeshRenderer), "blendShape.TeethRetract");
        AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, length, 100f));
    }

    // Маска слоя: только кости, в пути которых есть keyword
    static AvatarMask MakeMask(string path, string keyword)
    {
        AssetDatabase.DeleteAsset(path);
        var mask = new AvatarMask();
        mask.AddTransformPath(_root, true);
        for (int i = 0; i < mask.transformCount; i++)
            mask.SetTransformActive(i, mask.GetTransformPath(i).Contains(keyword));
        AssetDatabase.CreateAsset(mask, path);
        return mask;
    }

    static void WriteRotation(AnimationClip clip, Transform bone, Quaternion[] keys, float length)
    {
        string path = AnimationUtility.CalculateTransformPath(bone, _root);
        var x = new float[keys.Length];
        var y = new float[keys.Length];
        var z = new float[keys.Length];
        Vector3 previous = bone.localEulerAngles;
        for (int k = 0; k < keys.Length; k++)
        {
            Vector3 euler = ContinuousEuler(keys[k], previous);
            x[k] = euler.x; y[k] = euler.y; z[k] = euler.z;
            previous = euler;
        }
        SetCurve(clip, path, "localEulerAnglesRaw.x", LoopCurve(x, length));
        SetCurve(clip, path, "localEulerAnglesRaw.y", LoopCurve(y, length));
        SetCurve(clip, path, "localEulerAnglesRaw.z", LoopCurve(z, length));
    }

    static void WritePosition(AnimationClip clip, Transform bone, Vector3[] keys, float length)
    {
        string path = AnimationUtility.CalculateTransformPath(bone, _root);
        var x = new float[keys.Length];
        var y = new float[keys.Length];
        var z = new float[keys.Length];
        for (int k = 0; k < keys.Length; k++)
        {
            x[k] = keys[k].x; y[k] = keys[k].y; z[k] = keys[k].z;
        }
        SetCurve(clip, path, "m_LocalPosition.x", LoopCurve(x, length));
        SetCurve(clip, path, "m_LocalPosition.y", LoopCurve(y, length));
        SetCurve(clip, path, "m_LocalPosition.z", LoopCurve(z, length));
    }

    // Кривая-петля: последний ключ равен первому, касательные гладкие и на стыке
    static AnimationCurve LoopCurve(float[] values, float length)
    {
        int n = values.Length;
        float step = length / n;
        var keys = new Keyframe[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float prev = values[(i - 1 + n) % n];
            float next = values[(i + 1) % n];
            float slope = (next - prev) / (2f * step);
            keys[i] = new Keyframe(i * step, values[i % n], slope, slope);
        }
        return new AnimationCurve(keys);
    }

    // Углы Эйлера без скачков на 360°: выбираем вариант, ближайший к предыдущему ключу
    static Vector3 ContinuousEuler(Quaternion q, Vector3 previous)
    {
        Vector3 a = q.eulerAngles;
        Vector3 b = new Vector3(180f - a.x, a.y + 180f, a.z + 180f);
        a = NearestAngles(a, previous);
        b = NearestAngles(b, previous);
        return (b - previous).sqrMagnitude < (a - previous).sqrMagnitude ? b : a;
    }

    static Vector3 NearestAngles(Vector3 e, Vector3 previous)
    {
        return new Vector3(
            previous.x + Mathf.DeltaAngle(previous.x, e.x),
            previous.y + Mathf.DeltaAngle(previous.y, e.y),
            previous.z + Mathf.DeltaAngle(previous.z, e.z));
    }

    static void SetCurve(AnimationClip clip, string path, string property, AnimationCurve curve)
    {
        var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), property);
        AnimationUtility.SetEditorCurve(clip, binding, curve);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
#endif
