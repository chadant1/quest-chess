using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuestChess
{
    /// <summary>Every model, material and texture the game uses. Filled in by the editor script ProjectBuilder.</summary>
    [DefaultExecutionOrder(-200)]
    public sealed class GameAssets : MonoBehaviour
    {
        [Serializable]
        public sealed class WorldModel { public string id; public GameObject far, near; public Material sky; public Texture2D thumb; public TextAsset walk; }

        public static GameAssets I { get; private set; }

        [Tooltip("Pawn, Knight, Bishop, Rook, Queen, King")] public GameObject[] pieces;
        public GameObject[] shards;
        public GameObject board, pedestal, hammer, barrel, carriage, bomb;
        public WorldModel[] worlds;
        [Tooltip("Named <set>.<slot>, for example White.Body")] public Material[] materials;
        public Material glowAlpha, glowAdd, overlay;

        readonly Dictionary<string, Material> byName = new Dictionary<string, Material>();

        void Awake()
        {
            I = this;
            foreach (Material m in materials) if (m) byName[m.name] = m;
        }

        public Material Find(string name) { Material m; return byName.TryGetValue(name, out m) ? m : null; }

        /// <summary>Replaces imported placeholder materials with the ones named "set.slot".</summary>
        public GameObject Skin(GameObject go, string set)
        {
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    string slot = ms[i] ? ms[i].name.Split('.', ' ')[0] : "Body";
                    Material m = Find(set + "." + slot);
                    if (m) ms[i] = m; else Debug.LogWarning("No material for " + set + "." + slot);
                }
                r.sharedMaterials = ms;
            }
            return go;
        }

        public GameObject Spawn(GameObject prefab, string set, Transform parent)
        {
            GameObject go = Instantiate(prefab, parent, false);
            go.name = prefab.name;
            return Skin(go, set);
        }
    }
}
