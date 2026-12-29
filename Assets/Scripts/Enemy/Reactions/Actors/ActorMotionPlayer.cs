using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gelibolu.Actors
{
    // Plays one get-up clip in a private, manually evaluated graph. The enemy's own
    // Animator Controller keeps running underneath and takes over again on Dispose.
    internal sealed class ActorMotionPlayer
    {
        PlayableGraph graph;
        readonly AnimationClipPlayable playable;
        readonly AnimationClip clip;
        readonly Animator target;
        readonly AnimatorCullingMode previousCulling;
        readonly bool previousEvents, previousRootMotion;
        bool disposed;

        public ActorMotionPlayer(Animator animator, AnimationClip source)
        {
            target = animator; clip = source;
            previousCulling = animator.cullingMode;
            previousEvents = animator.fireEvents;
            previousRootMotion = animator.applyRootMotion;
            // The controller below must not make footstep sounds while the actor is on the floor.
            animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create("Get up " + animator.GetInstanceID());
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            playable = AnimationClipPlayable.Create(graph, source);
            playable.SetSpeed(0d);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            AnimationPlayableOutput.Create(graph, "Actor pose", animator).SetSourcePlayable(playable);
            graph.Play();
        }

        public static float Duration(ActorMobilityProfile profile, AnimationClip clip)
            => profile.PoseBlendDuration + clip.length / Mathf.Max(.1f, profile.GetUpPlaybackSpeed);

        /// <summary>Holds the first frame while the ragdoll pose blends into it, then plays.</summary>
        public void Evaluate(float clock, ActorMobilityProfile profile)
        {
            if (disposed || !graph.IsValid()) return;
            playable.SetTime(Mathf.Clamp((clock - profile.PoseBlendDuration) * profile.GetUpPlaybackSpeed, 0f, clip.length - .001f));
            graph.Evaluate(0f);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (graph.IsValid()) graph.Destroy();
            if (target == null) return;
            target.cullingMode = previousCulling;
            target.fireEvents = previousEvents;
            target.applyRootMotion = previousRootMotion;
        }
    }
}
