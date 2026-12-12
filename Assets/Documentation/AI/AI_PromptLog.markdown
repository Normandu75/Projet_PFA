# AI_PromptLog


Prompt : 26/09/26

    - Modèle : GPT-6.2

    - Outil : "non communiqué".

    - Objectif : Création d'une UI et du système d'inventaire. 

    - Prompt : J'aimerais réaliser sur Unity une roue d'inventaire. Pour l'activer je dois utiliser le bouton Y de ma manette ou le bouton Tab de mon clavier, ensuite la souris ou le stick gauche permet de séléctionner un item, pour ajouter dans mon slot d'inventaire rapide je dois appuyer sur  A ou le click gauche de ma souris, le menu se referme. Mon slot d'inventaire rapide permet d'utiliser l'objet équiper depuis la roue. Voici une ref de mon style d'inventaire en photo. Le systèmpe : on séléctionne l'objet qu'on veut utiliser et on l'utilise en appuyant sur un bouton. Créer moi le tout pour un objet de soin, je veux pouvoir le ramasser dans ma scène,ouvrir l'inventaire, le voir dans mon inventaire, et utiliser l'objet. Pour le style je veux une roue d'inventaire en bleue foncé avec un surlignement bleu claire des slots d'objets.

    - Résultat : Ce que le système fourni fait
        - Tab → ouvre/ferme la roue
        - Y manette → ouvre/ferme la roue
        - Souris → sélectionne un secteur
        - Stick gauche → sélectionne un secteur
        - Clic gauche → sélectionne/valide
        - A manette → valide
        - L'objet sélectionné est placé dans le slot rapide
        - La roue se ferme automatiquement
        - Le curseur reste visible et déverrouillé
        - Le slot rapide affiche l'icône et la quantité
        - E / X manette → utilise l'objet du slot rapide
        - Système de quantité/stack
        - Système de ramassage
        - Système de soin
        - ScriptableObject pour créer les objets
        - PlayerHealth
        - PlayerInventory
        - InventoryPickup
        - roue radiale à 8 secteurs
        - surbrillance du secteur sélectionné
        J'ai également ajouté un fichier InventoryWheelInput.inputactions avec les bindings de base.
        Fichier prêt à intégrer
        UIInventoryWheel_Unity_Source.zip

        Le ZIP contient notamment :
        Assets/
        └── UIInventoryWheel/
            ├── Input/
            │   └── InventoryWheelInput.inputactions
            │
            ├── Scripts/
            │   ├── Runtime/
            │   │   ├── InventoryItemData.cs
            │   │   ├── InventoryEntry.cs
            │   │   ├── PlayerInventory.cs
            │   │   ├── PlayerHealth.cs
            │   │   ├── InventoryPickup.cs
            │   │   ├── RadialInventoryWheel.cs
            │   │   ├── RadialInventorySlot.cs
            │   │   ├── QuickInventorySlotUI.cs
            │   │   └── PlayerInventoryInput.cs
            │   │
            │   └── Editor/
            │       └── InventoryWheelSetupWindow.cs
            │
            └── README.md

    - Vérifications humaines : Après intégrations de son système d'inventaire, le tout fonctionnait bien sur le moment. Cependant, une fois quelques tests réalisés plus tard et avoir validé les features. Il s'avère que la manière dont elle fonctionnait n'est pas cohérente avec ce que nous voulions. Nous avions l'idée d'avoir plusieurs objets dans notre jeu, leurs méthodes étaient écrites dans le script RuntimeInventoryUI, alors qu'un script pour chaque objet aurait été plus pertinent, pour la visibilité et la relecture ce choix n'est absolument pas pertinent, même avec des commentaires, le script arrivait à plus de 1000 lignes. De plus, certains scripts devant gérer le style ne paraissaient servir à rien car certains sont contrôlés dans le script ce script alors que certains créés par Codex n'affectaient pas l'affichage de la roue d'inventaire.

    - Fichier modifié : 10.

    - Commit associé : ef4b0d7.

    - Erreur 01 : Codex a répondu à un besoin fonctionnel immédiat sans proposer un système évolutif pour notre projet.
    Notre principale erreur a été de valider le système uniquement sur des critères fonctionnels, sans  prendre en compte la qualité de son fonctionnement. Nous avons considéré que le système était   satisfaisant puisqu'il fonctionnait, sans suffisamment étudier la manière dont il avait été conçu.
    L'ajout de nouveaux consommables risquait ainsi de complexifier davantage un script déjà volumineux. L'utilisation de l'intelligence artificielle a donc permis un gain de temps immédiat, mais a également introduit une dette technique susceptible de ralentir les développements futurs.
    Ce problème reste d’actualité. Toutefois, une refonte du système d’inventaire, reposant sur une conception plus réfléchie et un fonctionnement mieux adaptée, nous permettrait de mieux maîtriser l’intégration de nouvelles fonctionnalités au cours du second semestre. 

----------------------------------------------------------------------------------------------------------

*Les références d'outils et modèles suivant se trouvent dans AI_Usage.md*


Prompt 01 & Prompt 02 : 02/12/2026 

    - Contexte : Mise en place de l'environnement (P01) et ajout de l'animation procédurale sur le personnage  principales. (P02)

    - Objectif : Mettre en place l'animation du procédurale du personnage jouable, Swan. 

    - Niveau de réflexion : Max 

    - Prompt : Créer moi une branche, animation procédurale, pour faire tes modifications. Sur mon projet, j'aimerais que tu modifie les animations du personnage. Donc j'aimerais que tu fasses un    système d'animation procédural sur le personnage principal, l'objet Character_Iso. Voici les actions pour  une animation : Marcher, courir, ramasser un objet, changer du character_Iso à Robot ally (Il se baisse  et reste accroupi comme si il regardait un écran), se tourner de gauche à droite quand la caméra tourne.  Peut tu rajouter un système pour que le character iso s'accroupisse, et marche plus lentement. Les  animations modifieront les bones suivant : les genous, le dos, la main. Il faudrait ajouter une animation   lorsqu'il vise avec la grenade leurre. Une animation où il se tape le poignet comme une montre lorsqu'il   active un clone, l'animation se lance avant de lancer le clone. Une animation, lorsqu'il perd de la vie.  Il recule comme s'il c'était fait taper. J'aimerais que tu lui courbe le dos lorsqu'il se baisse, pour   que l'animation soit plus réaliste.Tu travailleras sur la scène LVL_TUTO_HUGO.

    - Résultat : J’ai créé la branche locale animation-procedurale et enregistré les modifications dans le commit bb44382. Le système est installé sur Character_Iso dans [LVL_TUTO_HUGO](/workspace/Projet_PFA/Assets/PFA/Scenes/LD_Hugo/LVL_IsoHugo/LVL_TUTO_HUGO.unity).

    La marche et la course conservent leurs clips de base, avec des transitions fondues et des ajustements  procéduraux des genoux, du dos et des mains. Le personnage pivote avec la caméra à l’arrêt, se penche    pour ramasser les objets et reste accroupi, dos courbé et regard baissé, pendant le contrôle de Robot  Ally. Il prend aussi une pose de visée pour la grenade leurre, tape sur son poignet avant l’apparition du    clone et recule lorsqu’il perd de la vie.

    La syntaxe C#, les références de la scène et l’ordre du geste de poignet et de l’apparition du clone ont été vérifiés statiquement. Le rendu et la fluidité restent à vérifier en mode Play. Le proxy bloque encore le téléchargement de Unity 6000.3.16f1. Le script et les accès nécessaires sont enregistrés dans le brouillon de l’environnement cloud, à valider dans les paramètres avant publication.

    - Fichiers modifiés : 11
    
    - Vérification humaine : Le mesh du personnage tremble pendant son déplacement, il tourne autour de lui-même. La direction de déplacement n'influançe plus sa rotation, et il tourne en continu quand il ést statique. De plus, il glisse sur le sol. Les animations fonctionnaient tout de même bien. La modification de 11 fichiers et les 215 lignes ajoutées sont énormes. Les metrics données au Character_Iso sont trop disproportionné, nous avons dû les changer.

    - Commit associé : bb44382

    Erreur 02 : Les animations demandées fonctionnaient globalement bien. Cependant, Codex a créé plusieurs problèmes inexistants dans des scripts déjà implémentés qui fonctionnaient très bien. Le principal problème a été dans la formulation du prompt qui était sûrement trop large, avec beaucoup de fonctionnalités sans définir suffisamment quel script il pouvait utiliser ou non. Nous nous sommes retrouvées avec 11 fichiers modifiés et 215 lignes ajoutées, à cause du niveau de réflexion très haut. Nous avons donc utilisé une nouvelle fois Codex de manière plus précise, en ciblant erreur par erreur, afin de régler les différents problèmes qu'il avait créés. Pour résoudre ces problèmes sans utiliser l'IA, nous aurions dû analyser les différences avec Git, mais cela allait nous prendre beaucoup trop de temps car les modifications étaient tout de même énormes. 
    Donc l'efficacité de l'IA peut être une limite pour nous, car le temps nécessaire à la compréhension de ce qu'il fait et la correction peut générer des heures supplémentaires. Lui faire réaliser de trop grandes tâches techniques sur un projet nous fait perdre un contrôle non négligeable.

----------------------------------------------------------------------------------------------------------

Prompt 38 : 09/12/2026

    - Contexte : Nous avons demlandées à Codex deux shaders, un pour l'occlusion et un d'ombre et lumière indispensable dans notre jeu. Le shader d'ombre créer par Codex ne permettait pas de voir des éléments précis dans le noir. Le fait d'avoir ajouter des lumières visibles avec Codex avait dérégler le système d'ouverture de porte avec le Robot_Ally.

    - Objectif : Voir les lumières indiquant aux joueur si une porte était ouverte ou non. Et appliquer un shader de dissimulation aux objet situé entre la caméra et le joueur.  

    - Niveau de réfléxion : Light. 

    - Prompt : Les light doors ne sont pas visible dans le noir, ce sont des lumières, ils faudrait les voirs dans le noir.
    Les Portes enfant de l'objet door, enfant de l'objet KeyObject, bloquent la vision et je n'ai pas l'impression qu'il ont le shader d'occlusion.
    Le robot Ally ne peut pas activer les portes ButtonDoor, je veux qu'il puisse activer l'ouverture des portes et changer la lumière du rouge au vert quand il rentre dans la box de collision.

    - Résultat : Les corrections de LVL_TUTO_HUGO sont publiées sur animation-procedurale. Commit f5c9021
    Le Robot Ally déverrouille la porte en entrant dans la zone ButtonDoor et fait passer son voyant au   vert. La porte s’ouvre seulement quand Character_Iso s’en approche.
    Les voyants rouges et verts restent visibles dans le noir, même hors du faisceau du robot.
    Les portes sous KeyObjects > Door s’estompent quand elles masquent le personnage. Le fondu agit sur la    visibilité du panneau et conserve le rendu de son matériau.

    La logique des portes et la compilation des shaders ont été vérifiées hors Unity. Le Play Mode reste à  vérifier, car le Cloud ne dispose pas d’une licence Unity valide.

    - Fichiers modifiés : 8

    - Commit associé : f5c9021

    - Vérification humaine : Le shader d'ombre ne s'appliquait pas aux éléments présent dans la liste. Le robot_ally pouvait de nouveau déverouiller les portes. L'objet demandée n'appliquait toujours pas le shader d'occlusion entre la caméra et le joueur. Après itérer plusieurs prompt, le problème du sahder d'occlusion était toujours d'actualité. J'ai demandé alors comment fonctionnait son système de shader de manière précise. J'ai compris alors que le mur ne possédait pas de collider, et qu'il utilisait les collider des objet pour le détecter. 

    Erreur 03 : L'une des principales limites rencontrée est le manque de compréhension du système d'occlusion généré par Codex. Il avait développé un système fonctionnel dans certaines situations, mais son fonctionnement n'avaient pas été suffisamment expliqués. Nous utilisions ainsi un système sans connaître son fonctionnement. L'absence de collider sur certains objets empêchait leur détection, alors que nous pensions initialement que le problème provenait directement de la création du système de shader d'occlusion. L'itération avec l'IA n'a pas permis d'identifier immédiatement cette cause. Après une analyse du Système que nous avons pu comprendre l'origine du problème. 