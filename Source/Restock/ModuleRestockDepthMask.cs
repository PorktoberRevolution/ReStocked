using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Restock
{
    public class ModuleRestockDepthMask : PartModule
    {
        // The name of the transform that has your mask mesh. The only strictly required property
        [KSPField] 
        public string maskTransform = "";

        [KSPField] 
        public string bodyTransform = "";

        // The name of the depth mask shader
        [KSPField] 
        public string shaderName = "DepthMask";

        // The render queue value for the mesh, should be less than maskRenderQueue
        [KSPField] 
        public int meshRenderQueue = 1000;

        // the render queue value for the mask, should be less than 2000
        [KSPField] 
        public int maskRenderQueue = 1999;


        // depth mask object transforms
        public Transform[] maskTransformObjects;

        // body object transform
        public Transform bodyTransformObject;

        // depth mask shader object
        public Shader depthShader;


        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            UpdateAllMaterials();

            // the part variant system is implemented extremely stupidly
            // so we have to make this whole module more complicated as a result
            GameEvents.onVariantApplied.Add(OnVariantApplied);
            GameEvents.onPartRepaired.Add(OnPartRepaired);
        }


        private void OnDestroy()
        {
            GameEvents.onVariantApplied.Remove(OnVariantApplied);
            GameEvents.onPartRepaired.Remove(OnPartRepaired);
        }


        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);

            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight) return;

            ResolveModelReferences();
        }


        // Resolves the mask/body transforms and the depth shader from the live part's model.
        // Kept separate from OnLoad so it can be re-run on demand: OnLoad only ever fires at
        // prefab-compile time (it early-returns in flight/editor), so a part instance whose
        // model is torn down and rebuilt at runtime - via a vessel reload, a part variant, or
        // a B9PartSwitch subtype change - would otherwise keep holding the now-destroyed
        // transforms that were captured against the prefab.
        private void ResolveModelReferences()
        {
            this.maskTransformObjects = base.part.FindModelTransforms(maskTransform);
            if (this.maskTransformObjects == null || this.maskTransformObjects.Length == 0)
            {
                this.LogError($"Can't find transform {maskTransform}");
                return;
            }

            if (bodyTransform.Length == 0)
            {
                this.bodyTransformObject = base.part.partTransform;
            }
            else
            {
                this.bodyTransformObject = base.part.FindModelTransform(bodyTransform);
                if (this.bodyTransformObject == null)
                {
                    this.LogError($"Can't find transform {bodyTransform}");
                    this.bodyTransformObject = base.part.partTransform;
                }
            }

            this.depthShader = Shader.Find(shaderName);
            if (this.depthShader == null)
            {
                this.LogError($"Can't find shader {shaderName}");
                return;
            }
        }


        // Re-resolves the cached model references when they are missing or have been
        // invalidated. Unity's overloaded equality treats a destroyed object as == null, so
        // this also catches transforms whose backing GameObject was destroyed by a model
        // rebuild after they were first captured.
        private void EnsureModelReferences()
        {
            if (depthShader != null
                && bodyTransformObject != null
                && maskTransformObjects != null
                && maskTransformObjects.Length > 0
                && !HasMissingTransform(maskTransformObjects))
            {
                return;
            }

            ResolveModelReferences();
        }


        private static bool HasMissingTransform(Transform[] transforms)
        {
            for (var i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] == null) return true;
            }

            return false;
        }


        public void OnVariantApplied(Part appliedPart, PartVariant variant)
        {
            // I dont know why changing part variants resets all the materials to their as-loaded state, but it does
            if (appliedPart == this.part) UpdateAllMaterials();
        }

        public void OnPartRepaired(Part repairedPart) 
        {
            // Part repair resets part of the mesh from the prefab, so it needs to be reapplied
            if (repairedPart == this.part) UpdateAllMaterials();
        }


        private void UpdateAllMaterials()
        {
            EnsureModelReferences();

            // If the references still could not be resolved (e.g. the model is mid-rebuild
            // this frame) there is nothing safe to update - skip instead of throwing inside
            // OnStart, which is what produced the "ModuleRestockDepthMask threw during
            // OnStart: NullReferenceException" spam.
            if (bodyTransformObject == null || maskTransformObjects == null || depthShader == null)
            {
                return;
            }

            var renderers = bodyTransformObject.GetComponentsInChildren<Renderer>(true);

            foreach (var renderer in renderers)
            {
                if (renderer == null || renderer.material == null) continue;
                var queue = renderer.material.renderQueue;
                if (queue <= maskRenderQueue) continue;
                queue = meshRenderQueue + ((queue - 2000) / 2);
                renderer.material.renderQueue = queue;
            }

            foreach (var maskObject in maskTransformObjects)
            {
                if (maskObject == null) continue;
                var renderer = maskObject.GetComponent<Renderer>();
                if (renderer == null || renderer.material == null) continue;
                renderer.material.shader = depthShader;
                renderer.material.renderQueue = maskRenderQueue;
            }
        }
    }
}