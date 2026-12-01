using System;
using UnityEngine;

namespace Combat.Runs
{
    // Glowing doorway behind the reward chest; touching it ends the cleared run.
    public class RunExit : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Action<Collider> onUsed;
        private bool used;

        // Builds the doorway from primitives under the parent, facing -Z local.
        public static RunExit Create(Transform parent, Vector3 localPosition, Color color, Action<Collider> onUsed)
        {
            var go = new GameObject("Run Exit");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;

            var exit = go.AddComponent<RunExit>();
            exit.onUsed = onUsed;

            Color frame = color * 0.5f;
            frame.a = 1f;
            Part(go.transform, "Post L", new Vector3(-1.1f, 1.4f, 0f), new Vector3(0.3f, 2.8f, 0.3f), frame, true);
            Part(go.transform, "Post R", new Vector3(1.1f, 1.4f, 0f), new Vector3(0.3f, 2.8f, 0.3f), frame, true);
            Part(go.transform, "Lintel", new Vector3(0f, 2.95f, 0f), new Vector3(2.5f, 0.3f, 0.3f), frame, true);
            Part(go.transform, "Field", new Vector3(0f, 1.4f, 0f), new Vector3(1.9f, 2.8f, 0.05f), color, false);

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.4f, -0.4f);
            trigger.size = new Vector3(1.9f, 2.8f, 1f);

            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = new Vector3(0f, 1.6f, -0.8f);
            light.type = LightType.Point;
            light.color = color;
            light.range = 6f;
            light.intensity = 3f;
            return exit;
        }

        private static void Part(Transform parent, string name, Vector3 pos, Vector3 size, Color color, bool solid)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = name;
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = size;
            if (!solid) Destroy(p.GetComponent<Collider>());
            var r = p.GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
            r.SetPropertyBlock(block);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (used || !other.CompareTag("Player")) return;
            used = true;
            onUsed?.Invoke(other);
        }
    }
}
