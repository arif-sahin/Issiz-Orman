using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace IssizOrman.Core
{
    /// <summary>
    /// Unity 6.3 URP GPU Resident Drawer compatibility helper.
    /// Marks dynamic MeshRenderers that mutate MaterialPropertyBlock at runtime with
    /// Unity's built-in DisallowGPUDrivenRendering component so static environment meshes
    /// batch on the GPU with zero fallback overhead or console warnings.
    /// </summary>
    public static class GpuResidentOptOut
    {
        private static readonly Type DisallowComponentType =
            typeof(GPUResidentDrawer).Assembly.GetType("UnityEngine.Rendering.DisallowGPUDrivenRendering");

        public static void Exclude(Renderer renderer)
        {
            if (renderer == null || DisallowComponentType == null)
            {
                return;
            }

            if (renderer is SkinnedMeshRenderer || renderer is SpriteRenderer)
            {
                return;
            }

            GameObject go = renderer.gameObject;
            if (go.GetComponent(DisallowComponentType) == null)
            {
                go.AddComponent(DisallowComponentType);
            }
        }
    }
}
