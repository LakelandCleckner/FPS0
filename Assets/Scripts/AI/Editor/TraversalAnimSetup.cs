using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Combat.AI.EditorTools
{
    // One-off: sets up the enemy climb and drop clips, the Traverse states and the EnemyTraversal component.
    // 1. Clip import: Humanoid, all clips sharing one avatar built from the Y Bot T-pose model, no loop,
    //    root motion baked per role. The clip files have no mesh or bind pose (downloaded without skin), so an
    //    avatar made from a clip itself takes its first frame as the rest pose and bends every limb wrong.
    // 2. A "Traverse" sub-state machine on each enemy controller's base layer.
    // 3. EnemyTraversal on every enemy prefab that has an EnemyMover.
    // Safe to run again: replaces the clips on existing states, skips what is in place. Delete after use.
    public static class TraversalAnimSetup
    {
        private const string ClipDir = "Assets/Imports/Kits/Mixamo/Climbing and Jumping/";
        private const string AvatarModel = ClipDir + "Y Bot.fbx"; // Mixamo Y Bot, T-pose, with skin
        private const string PrefabDir = "Assets/Prefabs/Enemies";
        private const string Tag = "[TraversalAnimSetup] ";

        private static readonly string[] Controllers =
        {
            "Assets/Animations/Player/ThirdPerson Weapon Packs/TP_Gunner.controller",
            "Assets/Animations/Enemies/Mixamo/Imports/Alien_Zombie/Ch44_nonPBR@Zombie Idle.controller",
        };

        // How the clip's root moves. Baked parts stay in the pose; the rest moves the enemy (root motion).
        private enum Role
        {
            StepOff, // walks forward off the edge; height stays in the pose, from the feet
            Land,    // all baked: lands in place from the clip's own air height
            Hang,    // moves forward and down into the hang
            Climb,   // moves up and forward over the lip
            WallLoop, // climbs a wall in place, looping
        }

        // Set by EnemyTraversal: speed of the step off, jump and landing states, and where the climbs are in their clips (0-1)
        private const string JumpSpeed = "TraverseJumpSpeed", EdgeTime = "TraverseEdgeTime", WallTime = "TraverseWallTime";
        // From an earlier version, removed when found
        private const string OldClimbSpeed = "TraverseClimbSpeed";

        // State name, clip file, role, speed
        private static readonly (string state, string clip, Role role, float speed)[] States =
        {
            ("Step Off", "Jumping Down(2)", Role.StepOff, 1f),
            ("Fall", "Falling To Landing", Role.Land, 0f),   // the landing's first frame, held
            ("Land", "Falling To Landing", Role.Land, 1f),
            ("Hard Land", "Hard Landing", Role.Land, 1f),
            ("Hang Drop", "Jumping To Hanging", Role.Hang, 1f),
            ("Climb Up", "Freehang Climb", Role.Climb, 1f),
            ("Climb Low", "Braced Hang To Crouch", Role.Climb, 1f),
            ("Jump Up", "Jumping Up", Role.Land, 1f),      // jumps in place to grab the edge
            ("Wall Climb Up", "Climbing Up Wall", Role.WallLoop, 1f),
            ("Jump Onto Wall", "Climbing(1)", Role.Climb, 1f), // runs at the wall and jumps on, into Wall Climb Up
            ("Climb Over Top", "Climbing To Top", Role.Climb, 1f),
            ("Climb Over Edge", "Climbing To Top", Role.Climb, 1f), // run backwards by EnemyTraversal, from the top down onto the wall
            ("Wall Climb Down", "Climbing Down Wall", Role.WallLoop, 1f),
        };

        // Clips used only in part: from and to (s). EnemyTraversal's measured path covers the same part.
        private static readonly (string clip, float from, float to)[] Parts =
        {
            ("Climbing(1)", 0.6f, 1.75f), // the last running step to both hands and feet on the wall
        };

        // States whose speed is also multiplied by the jump speed (Fall is a held pose)
        private static readonly string[] JumpSpeedStates = { "Step Off", "Land", "Hard Land", "Hang Drop", "Jump Up" };
        // States EnemyTraversal plays itself, by setting the time in the clip
        private static readonly string[] EdgeTimeStates = { "Climb Up", "Climb Low", "Climb Over Top", "Climb Over Edge", "Jump Onto Wall" };
        private static readonly string[] WallTimeStates = { "Wall Climb Up", "Wall Climb Down" };

        [MenuItem("FPS0/Enemies/Set Up Traversal Animations", priority = 600)]
        public static void Run()
        {
            var avatar = BuildAvatar();
            if (avatar == null) return;
            foreach (var (_, clip, role, _) in States.GroupBy(s => s.clip).Select(g => g.First()))
                Import(ClipDir + "Y Bot@" + clip + ".fbx", clip, role, avatar);

            foreach (var path in Controllers) AddStates(path);
            AddComponentToPrefabs();

            AssetDatabase.SaveAssets();
            Debug.Log(Tag + "Done.");
        }

        // The one avatar every clip copies: built from the Y Bot model in its real T-pose
        private static Avatar BuildAvatar()
        {
            var importer = AssetImporter.GetAtPath(AvatarModel) as ModelImporter;
            if (importer == null) { Debug.LogError(Tag + "No T-pose model at " + AvatarModel); return null; }
            if (importer.animationType != ModelImporterAnimationType.Human
                || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel || importer.importAnimation)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = false;
                importer.SaveAndReimport();
            }
            var avatar = AssetDatabase.LoadAllAssetsAtPath(AvatarModel).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError(Tag + "Y Bot avatar is missing or not a valid Humanoid: open " + AvatarModel + " > Rig > Configure.");
                return null;
            }
            return avatar;
        }

        private static void Import(string path, string name, Role role, Avatar avatar)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) { Debug.LogError(Tag + "No model at " + path); return; }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.importAnimation = true;

            var src = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                ? importer.clipAnimations[0]
                : importer.defaultClipAnimations.FirstOrDefault();
            if (src == null) { Debug.LogError(Tag + "No take in " + path); return; }

            foreach (var part in Parts)
            {
                if (part.clip != name) continue;
                var take = importer.importedTakeInfos.FirstOrDefault(t => t.name == src.takeName);
                if (take.sampleRate <= 0f) { Debug.LogError(Tag + "Can't read the frame rate of " + path); return; }
                src.firstFrame = Mathf.Round(part.from * take.sampleRate);
                src.lastFrame = Mathf.Round(part.to * take.sampleRate);
            }

            src.name = name;
            src.loopTime = role == Role.WallLoop;
            src.loop = false;
            src.lockRootRotation = true;
            src.keepOriginalOrientation = true;
            switch (role)
            {
                case Role.StepOff:
                    src.lockRootHeightY = true; src.heightFromFeet = true; src.keepOriginalPositionY = false;
                    src.lockRootPositionXZ = false;
                    break;
                case Role.Land:
                    src.lockRootHeightY = true; src.heightFromFeet = false; src.keepOriginalPositionY = true;
                    src.lockRootPositionXZ = true; src.keepOriginalPositionXZ = true;
                    break;
                case Role.Hang:
                    src.lockRootHeightY = false; src.heightFromFeet = true; src.keepOriginalPositionY = false;
                    src.lockRootPositionXZ = false;
                    break;
                case Role.Climb:
                case Role.WallLoop:
                    // Height measured from the feet, so matching the root onto the top point puts the feet there
                    src.lockRootHeightY = false; src.heightFromFeet = true; src.keepOriginalPositionY = false;
                    src.lockRootPositionXZ = false;
                    break;
            }
            importer.clipAnimations = new[] { src };
            importer.SaveAndReimport();
        }

        private static AnimationClip Clip(string name)
        {
            string path = ClipDir + "Y Bot@" + name + ".fbx";
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) Debug.LogError(Tag + "No clip in " + path);
            return clip;
        }

        private static void AddStates(string path)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null) { Debug.LogError(Tag + "No controller at " + path); return; }

            var root = controller.layers[0].stateMachine;
            bool writeDefaults = root.defaultState == null || root.defaultState.writeDefaultValues;

            var sub = root.stateMachines.Select(c => c.stateMachine).FirstOrDefault(m => m.name == "Traverse");
            if (sub == null) sub = root.AddStateMachine("Traverse", new Vector3(500f, 300f, 0f));

            foreach (var speedName in new[] { JumpSpeed, EdgeTime, WallTime })
                if (controller.parameters.All(p => p.name != speedName))
                    controller.AddParameter(new AnimatorControllerParameter
                        { name = speedName, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            int i = 0;
            foreach (var (stateName, clipName, _, speed) in States)
            {
                var clip = Clip(clipName);
                var state = sub.states.Select(c => c.state).FirstOrDefault(s => s.name == stateName);
                if (state == null) state = sub.AddState(stateName, new Vector3(300f, 60f * i, 0f));
                state.motion = clip;
                state.speed = speed;
                state.speedParameterActive = JumpSpeedStates.Contains(stateName);
                state.speedParameter = state.speedParameterActive ? JumpSpeed : "";
                bool edge = EdgeTimeStates.Contains(stateName);
                state.timeParameterActive = edge || WallTimeStates.Contains(stateName);
                state.timeParameter = !state.timeParameterActive ? "" : edge ? EdgeTime : WallTime;
                state.writeDefaultValues = writeDefaults;
                state.iKOnFeet = false;
                i++;
            }
            foreach (var old in controller.parameters.Where(p => p.name == OldClimbSpeed)) controller.RemoveParameter(old);
            EditorUtility.SetDirty(controller);
            Debug.Log(Tag + "Traverse states on " + controller.name);
        }

        private static void AddComponentToPrefabs()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || asset.GetComponent<EnemyMover>() == null || asset.GetComponent<EnemyTraversal>() != null) continue;
                // Variants get it from their base
                if (PrefabUtility.GetPrefabAssetType(asset) == PrefabAssetType.Variant)
                {
                    var src = PrefabUtility.GetCorrespondingObjectFromSource(asset);
                    if (src != null && src.GetComponent<EnemyMover>() != null) continue;
                }
                var contents = PrefabUtility.LoadPrefabContents(path);
                if (contents.GetComponent<EnemyTraversal>() == null) contents.AddComponent<EnemyTraversal>();
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                PrefabUtility.UnloadPrefabContents(contents);
                Debug.Log(Tag + "EnemyTraversal on " + path);
            }
        }
    }
}
