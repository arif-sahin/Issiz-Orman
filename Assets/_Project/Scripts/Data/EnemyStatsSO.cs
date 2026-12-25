using UnityEngine;

namespace IssizOrman.Data
{
    [CreateAssetMenu(fileName = "EnemyStats", menuName = "IssizOrman/Data/Enemy Stats")]
    public class EnemyStatsSO : ScriptableObject
    {
        public string displayName = "Bozkir Cakali";
        public bool isAlpha = false;
        public int maxHealth = 50;
        public float moveSpeed = 2.5f;
        public float chaseSpeed = 5.2f;
        public float detectionRange = 10f;
        public float attackRange = 2.2f;
        public float telegraphDuration = 0.4f;
        public float lungeDuration = 0.25f;
        public float lungeSpeed = 10f;
        public int attackDamage = 12;
        public float recoverDuration = 0.6f;
        public float visualScale = 1f;

        [Range(0f, 1f)]
        public float dropPotionChance = 0.4f;
    }
}
