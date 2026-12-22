using UnityEngine;

namespace Combat.AI
{
    // On the Animator object: hands root motion to the enemy's EnemyTraversal during climbs and drops.
    // Outside a traversal the motion is dropped, as before (the body never moved the Animator object).
    [RequireComponent(typeof(Animator))]
    public class TraversalRootMotion : MonoBehaviour
    {
        public EnemyTraversal Owner { get; set; }

        private Animator animator;

        private void Awake() => animator = GetComponent<Animator>();

        private void OnAnimatorMove()
        {
            if (Owner != null) Owner.ApplyRootMotion(animator.deltaPosition, animator.deltaRotation);
        }
    }
}
