# AI_REVIEW — Revue critique de l’intelligence artificielle

## 1. Analyse critique de notre utilisation de l’IA

Dans nos prompts, nous expliquons principalement ce que nous voulons obtenir en jeu. Nous donnons les noms des objets concernés, les comportements souhaités et parfois des références à d’autres jeux. Cependant, nous ne précisons pas toujours comment nous souhaitons organiser le code. Nous laissons donc l’IA prendre certaines décisions techniques à notre place.

### Animation procédurale — Trop de demandes dans un seul prompt

Pour la création des animations procédurales, nous avons demandé à Codex de réaliser plusieurs animations dans un seul prompt. Il a modifié 11 fichiers et ajouté 215 lignes de code.

Lors de nos tests, nous avons remarqué que le personnage tremblait, tournait sur lui-même et glissait sur le sol. Nous avons dû réaliser plusieurs prompts pour régler chaque problème séparément et modifier nous-mêmes les métriques du personnage.

Nous aurions dû demander une animation à la fois, relire le code et tester les modifications avant de passer à la suivante. Cela nous aurait permis de mieux comprendre les changements effectués et de trouver plus facilement l’origine des problèmes.

### Shader d’occlusion — Un système que nous ne maîtrisions pas

Dans nos prompts, nous expliquions le rendu visuel que nous souhaitions obtenir, sans forcément comprendre comment le shader fonctionnait. Malgré plusieurs demandes de correction, le problème était toujours présent.

Nous avons finalement demandé à Codex de nous expliquer son système. Nous avons alors compris qu’il utilisait les colliders pour détecter les objets entre la caméra et le joueur. Le mur concerné ne possédait tout simplement pas de collider.

Nous aurions dû lire le script et vérifier les composants de nos objets dans Unity avant de demander à Codex de modifier plusieurs fois son code. La solution identifiée était bien plus simple que les modifications demandées.

### Inventaire — Une mauvaise organisation du code

Pour la création de l’inventaire, notre prompt décrivait les commandes, les fonctionnalités et le style de l’interface. Cependant, nous n’avions pas précisé comment nous voulions organiser les scripts.

Le système fonctionnait lors des premiers tests, mais nous avons remarqué par la suite que le script `RuntimeInventoryUI` dépassait les 1 000 lignes. Il gérait à la fois l’interface et les effets des objets consommables. Certains scripts censés gérer le style de l’inventaire ne semblaient pas non plus avoir d’effet sur son affichage.

Nous aurions préféré avoir des scripts séparés pour gérer les différents objets et l’interface. Cela aurait facilité la lecture du code et l’ajout de nouveaux consommables.

Ce problème est toujours d’actualité. Une refonte de l’inventaire au second semestre nous permettrait de mieux organiser nos scripts et d’avoir plus de contrôle sur les nouvelles fonctionnalités.

## 2. Critique de l’architecture

L’organisation de certains systèmes déjà présents dans notre projet a facilité le travail de Codex. C’est notamment le cas du Robot Ally. Le script `S_Robot_Follow_Player` et le NavMesh déjà présents dans notre niveau ont permis d’ajouter le calcul des trajets sans avoir à refaire entièrement le système de déplacement.

Cependant, le déplacement du robot reste compliqué dans certaines zones étroites, notamment entre deux murs ou deux objets.

Certains systèmes devraient également être mieux organisés et séparés. Les animations peuvent perturber le déplacement du personnage, l’occlusion nécessite la présence de colliders et les effets des consommables sont directement gérés dans le script de l’interface utilisateur.

Si nous souhaitons faire évoluer notre PFE vers un projet commercial, il faudrait mieux séparer les rôles de nos scripts, créer davantage de composants réutilisables et documenter le fonctionnement de nos systèmes. Cela faciliterait l’ajout de nouvelles fonctionnalités et le travail entre les membres du groupe.

## 3. Bilan de notre utilisation de l’IA

L’utilisation de l’IA nous a permis de gagner du temps sur la création des animations, des interfaces, des shaders et de certaines mécaniques de gameplay.

Cependant, nous avons également passé du temps à lui demander de corriger ses erreurs, à relire son code et à tester les fonctionnalités. Nous n’avons pas relevé précisément le temps passé sur ces tâches, il est donc difficile de savoir combien de temps nous avons réellement gagné.

Les tests en Play Mode, les choix de Game Design, la vérification du rendu visuel et les réglages des métriques ont été réalisés par notre équipe.

Avec du recul, lorsque nous rencontrions un problème, nous avions tendance à demander directement à l’IA de le régler plutôt que de chercher nous-mêmes son origine. Nous avons parfois enchaîné plusieurs prompts alors qu’une lecture du script ou une vérification dans l’Inspector aurait permis de comprendre le problème.

Notre objectif est d’utiliser l’IA pour nous accompagner dans le développement, sans perdre le contrôle de notre code et en restant capables de modifier nos systèmes par nous-mêmes.