# Préproduction IIS

## Périmètre

Un script de préparation de serveur fourni pour la préproduction a été analysé : `Install-SLM-PreprodServer.ps1`. Il prévoit IIS, l'authentification Windows, Web Deploy, le Hosting Bundle .NET 10, SQL Server Express, une base SQL et une publication depuis Visual Studio. Il cible notamment un serveur autonome en groupe de travail ; il ne crée ni domaine Active Directory ni DNS. Une publication Web Deploy réussie ne garantit pas que l'application démarre, que les migrations sont appliquées ou que les autorisations fonctionnent.

**Ce script n'est pas fourni comme installateur du projet et ne doit pas être exécuté en l'état.** La liste ci-dessous conserve les points à corriger et à valider avant son intégration opérationnelle. Les adresses, comptes et certificats d'un environnement ne doivent pas être incorporés au dépôt.

## Points à corriger dans l'installateur

- La version fournie a été modifiée pour ne plus désactiver le pare-feu, mais n'utilise toujours pas son paramètre de restriction d'adresse distante et ne crée aucune règle. Créer et vérifier des règles entrantes limitées aux adresses et ports explicitement autorisés ; contrôler également les règles IIS existantes. L'accès à Web Deploy sur 8172 doit être limité aux postes de publication autorisés, pas ouvert sur Internet. Si une version précédente a désactivé le pare-feu, le rétablir séparément après vérification des règles.
- `SupportsShouldProcess` est déclaré mais les opérations ne sont pas protégées par `ShouldProcess` : `-WhatIf` ne constitue donc pas une simulation fiable. Protéger toutes les modifications et les processus d'installation, et tester les scénarios `-WhatIf`, première installation et réexécution.
- Les téléchargements utilisent des URL et des contrôles de taille insuffisants pour garantir provenance et intégrité. Utiliser des sources Microsoft vérifiées et valider la signature Authenticode et, lorsque disponible, l'empreinte avant toute exécution. Échouer explicitement si un chemin d'installateur fourni est invalide, sans téléchargement de substitution silencieux.
- Le script modifie la configuration WMSvc et la liaison TLS HTTP.sys du port 8172, potentiellement partagées avec d'autres sites, sans vérifier leur propriétaire ni préserver les réglages existants. Détecter les conflits et refuser toute modification partagée non explicitement autorisée ; vérifier le comportement sur un serveur vierge et un serveur déjà configuré.
- Les liaisons HTTPS utilisant des adresses IP comme en-têtes de site et les liaisons multiples sans SNI doivent être revues : distinguer IP d'écoute, nom DNS, NAT et certificat, vérifier le SAN et les collisions de liaisons. Préférer un nom DNS intranet et un certificat approuvé ; un certificat temporaire auto-signé est réservé à un laboratoire isolé.
- Le compte de publication est local, son nom peut être tronqué automatiquement et certaines permissions Web Deploy sont laissées à configurer manuellement. Refuser les noms invalides sans les modifier, expliciter les prérequis, les droits et la délégation IIS, puis vérifier une publication avec un compte non administrateur. Ne pas enregistrer de mot de passe dans le dépôt ou les journaux.
- La base et le login IIS sont créés mais les migrations ne sont pas appliquées et la connexion de l'application n'est qu'affichée. Prévoir une configuration persistante hors des fichiers publiés, puis une étape de migration explicite et vérifiée. Le rôle `db_owner` accordé au pool est large : distinguer les droits nécessaires aux migrations de ceux de l'exécution courante et limiter les droits. `TrustServerCertificate=True` ne valide pas l'identité du serveur SQL ; utiliser un certificat SQL approuvé lorsque possible.
- Les clés ASP.NET Core Data Protection et les paramètres SQL enregistrés doivent survivre aux redémarrages et aux publications, avec sauvegarde et ACL adaptées. Le script ne configure pas ce stockage. Valider la conservation et le déchiffrement des secrets SMTP et des connecteurs après recyclage et redéploiement.
- Vérifier les codes de retour, les redémarrages requis, la compatibilité PowerShell 5.1 et l'idempotence de chaque étape. Ne pas poursuivre comme si l'installation était terminée après une opération nécessitant un redémarrage ou une étape manuelle non vérifiée.

## Authentification et démarrage

Hors `Development`, l'application utilise l'authentification Windows et réserve l'administration au groupe `SLM_Admin`. Le script externe prévoit les groupes locaux `SLM_Admin`, `SLM_Technicien`, `SLM_Exploitation`, `SLM_Demandeur` et `SLM_Validateur` s'ils n'existent pas, sans ajouter de membres ni créer de compte administrateur propre à l'application. Il ne transfère ni ne supprime les anciens groupes. Ajouter manuellement les membres appropriés avant déploiement et tester l'accès administrateur. Appliquer la migration des rôles après sauvegarde, conformément au README. En groupe de travail, la portée des comptes locaux, l'authentification des postes distants et la résolution du groupe doivent être validées ; le connecteur LDAP ne remplace pas l'authentification Windows du site.

Le nom ou l'adresse d'accès est fourni au lancement via `HostName` ; pour un certificat temporaire, fournir les IP d'accès via `CertificateIpAddresses`. Aucune adresse de l'environnement n'est préremplie. Les adresses de certificat ne constituent pas une restriction réseau.

Utiliser `Staging` pour la préproduction, jamais `Development` sur un serveur exposé : en développement une identité fictive reçoit les droits administrateur. Ne pas interpréter le succès de publication comme une vérification d'accès.

Pour conserver `Staging` lors de la publication IIS depuis Visual Studio, ajouter `<EnvironmentName>Staging</EnvironmentName>` dans le `PropertyGroup` du profil `.pubxml` de préproduction. Le SDK génère alors la variable `ASPNETCORE_ENVIRONMENT` dans le `web.config` publié. Les profils `.pubxml` sont locaux et ignorés par Git : reproduire ce réglage sur chaque poste de publication, sans versionner les adresses ni les identifiants. Ne pas appliquer ce réglage au profil de production. Vérifier le `web.config` et l'environnement affiché dans le bandeau après publication ; des variables configurées ailleurs peuvent entrer en conflit.

## Vérifications avant utilisation

1. Installer IIS, l'authentification Windows, le Hosting Bundle .NET 10 et Web Deploy à partir de médias vérifiés ; redémarrer si nécessaire. Configurer HTTPS et une restriction réseau adaptée pour le site et le service de publication.
2. Configurer la chaîne `ConnectionStrings__ServerLifecycleManager` de façon persistante et protégée, ou utiliser la configuration SQL de l'administration ; vérifier l'identité SQL réellement utilisée. Attention : une configuration SQL précédemment enregistrée par l'application peut remplacer la chaîne de l'environnement au démarrage.
3. Appliquer explicitement les migrations EF Core après sauvegarde et vérification des droits. Les scripts SQL et l'administration sont décrits dans le README ; la création d'une base vide ne suffit pas.
4. Publier l'application, puis vérifier la réponse HTTPS avec un certificat approuvé, l'authentification Windows, l'accès d'un administrateur et le refus d'un utilisateur non autorisé. Tester la lecture et l'écriture SQL, les connecteurs configurés et les journaux.
5. Recycler le pool et republier ; vérifier que la configuration et les secrets restent lisibles. Documenter les droits effectifs, sauvegardes, règles de pare-feu et opérations de reprise avant de considérer la préproduction prête.

Ces opérations doivent être adaptées et validées par un administrateur sur le serveur cible ; elles ne constituent pas une procédure automatisée validée de bout en bout.
