public enum EnemyState
{
    Roaming,       // Patrouille.
    Chasing,       // Poursuite du joueur ou du clone.
    Surveillance,  // Soupçon en cours de confirmation.
    Distracted,    // Recherche ou diversion.
    BreakingLocker // Inspection d'une cachette repérée.
}
