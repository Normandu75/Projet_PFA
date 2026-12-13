# Projet PFA — Audit, nettoyage et Git

1. Périmètre et méthode

    L’audit porte sur `main` au commit `c34558f` et `animation-procedurale` au commit `01c4c9a`. Sur `main`,    l’inventaire recense 44 scènes, 47 prefabs, 4 Animator Controllers, 2 fichiers `.anim` et 114 scripts C#.  Des clips supplémentaires sont importés depuis des FBX.

    L’analyse a couvert les scripts C#, les références des scènes et des prefabs, les GUID des assets, les  états d’animation et les dépendances Unity. Deux défauts de logique ont été reproduits dans des tests C#     isolés à partir des méthodes existantes.

    L’éditeur Unity `6000.3.16f1` a été lancé sur des copies isolées. Le message `No valid Unity Editor     license found` a empêché l’ouverture du projet. Les vérifications dans l’Inspector et en Play Mode  restent à effectuer.

    L’audit a été mené en lecture seule. Les corrections ci-dessous sont proposées à partir des éléments    vérifiés.

2. Problèmes observés

    ### Joueur encore vivant à 0 PV

        - Gravité — Haute.
        - Preuve — `S_HealthBar.TakeDamage` déclenche la mort lorsque les PV passent sous zéro. Le test     isolé   avec 100 PV et 100 dégâts donne 0 PV et aucun appel à `Dead()`.
        - Correction Remplacer if (currentHealth < 0) par if (currentHealth <= 0) dans TakeDamage().
        - Validation attendue — Un dégât exact ou supérieur aux PV restants déclenche la mort. Un dégât     reçu    après la mort ne relance pas le redémarrage.

    ### Ajout partiel à l’inventaire signalé comme un échec

        - Gravité — Haute.
        - Preuve — Avec trois objets demandés pour deux places disponibles, `InventoryManager.AddItem`  ajoute   deux objets et renvoie `false`. Les pickups peuvent alors laisser l’objet entier au sol.
        - Correction — Vérifier la capacité avant tout ajout intégral. Si le ramassage partiel est  souhaité,    renvoyer la quantité réellement ajoutée et la déduire de l’objet au sol.
        - Validation attendue — Avec trois objets et deux places libres, soit l’ajout est refusé et     les     quantités restent identiques, soit deux objets sont ajoutés et il en reste un au sol.

    ### Déplacement susceptible d’être traité deux fois

        - Gravité — Haute.
        - Preuve — `S_Character_Controller.FixedUpdate` appelle `Movement()`. `S_Input_Iso.FixedUpdate`     peut    faire le même appel lorsque l’animation procédurale est absente.
        - Correction Suppression du Fixed Updated dans S_Input_Iso.
        - Validation attendue — `Movement()` est appelé une fois par pas physique. Le déplacement,  l’arrêt au   joystick et la poussée sont vérifiés dans les deux scènes Hugo.

    ### Ramassage clavier dépendant de l’animation

        - Gravité — Haute.
        - Preuve — Dans `HealthPickUp.Update`, la touche `V` exige `playerAnimation != null`. Le bouton `A`fonctionne sans cette condition.
        - Correction — Modiciation du Script HealthPickUp, et de la condition avec la touche V.
        - Validation attendue — Un soin peut être ramassé avec `V` et avec `A` dans le tutoriel et le niveau suivant.

3. Limites restantes et critères de clôture

### Vérifications effectuées en Play Mode

- Santé Le passage à 0 PV a été testé avec des dégâts égaux ou supérieurs aux PV restants. Un second coup avant le rechargement a aussi été vérifié pour contrôler que la mort ne se déclenche qu’une fois.
- Inventaire — Le ramassage d’un lot dépassant la capacité disponible a été testé. La vérification a porté sur deux éléments, la quantité ajoutée à l’inventaire et celle restant au sol.
- Déplacement — Le déplacement, l’arrêt au relâchement du joystick et la poussée des caisses ont été vérifiés dans les scènes Hugo concernées après le retrait du `FixedUpdate()` redondant.
- Ramassage — Le ramassage d’un soin avec `V` au clavier et `A` à la manette a été vérifié dans le tutoriel et le niveau suivant.

### Limites restantes

Les essais couvrent les quatre problèmes identifiés. Le résultat détaillé de chaque essai et le commit testé restent à consigner pour que l’équipe puisse les reproduire. La vérification Play Mode de ce lot ne couvre pas les autres constats de l’audit, notamment la navigation, les portes et le rendu des shaders.

### Critère de clôture

Ce lot peut être déclaré validé si les quatre essais effectués correspondent aux résultats attendus de la partie 2. Pour chaque essai, consigner la scène, le commit testé et le résultat observé.



4. Problèmes à gravité moyenne 

### Progression du tutoriel vers le niveau à confirmer

- Gravité — Moyenne.
- Preuve — `EditorBuildSettings.asset` inscrit le menu, `LVL_TUTO_HUGO` et `LVL_IsoHugo` dans le build. Aucun chargement C# explicite de `LVL_IsoHugo` n’a été trouvé.
- Correction — Suppression d'une scène LVL_IsoHugo, inutile dans notre projet.
- Validation attendue — Le joueur peut partir du menu, terminer le tutoriel.

### Logique dupliquée dans les scripts de ramassage

- Gravité — Moyenne.
- Preuve — `ClonePickUP`, `GrenadePickUp`, `S_Battery_Pickup` et `HealthPickUp` ont des corps de `OnTriggerEnter` identiques. Certaines conditions de saisie divergent. Plusieurs scripts peuvent aussi lire le même appui sur `A`.
- Correction — Utiliser un composant commun configuré par `InventoryItem`. Faire traiter l’appui par le contexte actif, comme le dialogue, la roue d’inventaire ou l’interaction en jeu. Migrer un type d’objet à la fois.
- Validation attendue — Un appui produit une seule action, y compris avec deux pickups à portée, un dialogue ouvert ou la roue d’inventaire ouverte.

### Fondu appliqué à plusieurs pans d’un mur composé

- Gravité — Moyenne.
- Preuve — Dans `LVL_TUTO_HUGO`, `Joined Wall Meshes` contient une référence vide. Le fondu peut donc affecter l’ensemble du `MeshRenderer` détecté.
- Correction — Renseigner les `MeshCollider` concernés ou séparer les renderers par pan lorsque le décor le permet.
- Validation attendue — Le pan qui masque le joueur s’efface pendant que les autres pans conservent leur rendu.
