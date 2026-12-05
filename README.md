# Server Lifecycle Manager

Application intranet de gestion des demandes de réforme de serveurs.

## Prérequis

- Windows 10/11 ou Windows Server compatible.
- SDK .NET 10 installé (`dotnet --list-sdks` pour vérifier).
- Visual Studio 2026 avec la charge de travail ASP.NET et développement Web, ou un terminal PowerShell.
- Accès Internet ou à une source NuGet configurée pour restaurer les packages.

SQL Server et IIS ne sont pas nécessaires pour lancer l’application en local. En environnement `Development`, l’application utilise automatiquement une identité locale de démonstration avec accès administrateur, afin de tester le tableau de bord sans domaine. Cette identité de développement n’est pas une authentification réelle : ne déployez jamais l’application avec l’environnement `Development` ni ne l’exposez sur le réseau. Dans les autres environnements, l’authentification Windows/AD protège l’administration, réservée au groupe `SLM_Admin`. La connexion SQL Server peut être configurée et testée depuis l’administration ; le schéma initial, l’audit et les fiches brouillon disposent déjà de migrations EF Core, tandis que le workflow métier détaillé reste à créer.

Le thème clair ou sombre se règle dans **Paramètres du profil**. Il est conservé dans le navigateur utilisé, et non synchronisé entre appareils ou comptes. Le bandeau affiche à côté du profil l’environnement ASP.NET Core effectif, par exemple `Staging` ou `Production` ; il ne s’agit pas de la configuration de compilation `Release`.

En environnements `Development` et `Staging`, des étiquettes discrètes comme `PAGE-ADMINISTRATION` et `ONGLET-ADMIN-WORKFLOWS` identifient les principales pages, rubriques et formulaires. Communiquez ces repères pour préciser une demande de modification. Elles ne s’affichent pas dans les autres environnements.

Pour la préproduction IIS, consultez [les prérequis, risques et vérifications](documentation/Preproduction.md). Le dépôt contient `scripts/Install-SLM-StagingServer.ps1` pour préparer les ressources d'un serveur autonome neuf ; ses prérequis, étapes manuelles et limites de validation sont précisés dans ce document. Testez-le d'abord sur une VM isolée.

## Installation et lancement en local

Depuis le répertoire racine du dépôt :

```powershell
dotnet restore .\ServerLifecycleManager.slnx
dotnet build .\ServerLifecycleManager.slnx
dotnet dev-certs https --trust
dotnet run --project .\src\ServerLifecycleManager.Web\ServerLifecycleManager.Web.csproj --launch-profile https
```

Acceptez la demande de confiance du certificat de développement, si Windows l’affiche. L’application est alors accessible à l’adresse <https://localhost:7251/>. Le profil redirige également le trafic HTTP de <http://localhost:5166/> vers HTTPS.

Pour arrêter l’application, utilisez `Ctrl+C` dans le terminal qui l’exécute.

Le lancement HTTP seul est aussi disponible avec le profil `http` :

```powershell
dotnet run --project .\src\ServerLifecycleManager.Web\ServerLifecycleManager.Web.csproj --launch-profile http
```

L’adresse correspondante est <http://localhost:5166/>.

## Connecteurs d’inventaire

La page `/administration` présente Active Directory, GLPI, MECM, VMware vCenter et Nutanix dans des onglets dédiés permettant de configurer, enregistrer et tester chaque connecteur en lecture seule. Hors environnement `Development`, son accès est réservé aux membres du groupe Windows/AD `SLM_Admin`. Les paramètres non secrets sont stockés dans `IntegrationConnectorConfigurations` ; les secrets saisis sont protégés avec ASP.NET Core Data Protection, jamais réaffichés et conservés lorsqu’un champ secret est laissé vide. Les paramètres existants de l’hôte restent utilisables comme valeurs de repli. Il faut appliquer les migrations SQL dans l’onglet Base de données avant de sauvegarder les réglages. Le secret SMTP est également chiffré avant son stockage dans SQL Server et n’est jamais relu dans l’interface.

Dans `src/ServerLifecycleManager.Web/appsettings.json` ou via les variables d’environnement, renseignez les paramètres non secrets :

- `Integrations:Glpi:BaseUrl` : URL racine GLPI, par exemple `https://glpi.exemple.intra/`.
- `Integrations:Glpi:ClientId` et `Integrations:Glpi:Username` : client OAuth2 et compte technique GLPI.
- `Integrations:Mecm:AdminServiceUrl` : URL AdminService, par exemple `https://smsprovider.exemple.intra/AdminService`.
- `Integrations:ActiveDirectory:LdapServer` : URL LDAPS, par exemple `ldaps://dc01.exemple.intra:636`.
- `Integrations:ActiveDirectory:SearchBaseDn` : base de recherche, par exemple `DC=exemple,DC=intra`.
- `Integrations:VCenter:BaseUrl` : URL HTTPS de la racine vCenter, par exemple `https://vcenter.exemple.intra/`.
- `Integrations:VCenter:Username` : compte de service vCenter dédié à la lecture de l’inventaire.
- `Integrations:VCenter:Password` : mot de passe de ce compte, fourni uniquement via un mécanisme de secrets ou une variable d’environnement protégée (`Integrations__VCenter__Password`).
- `Integrations:Nutanix:BaseUrl` : URL HTTPS racine de Prism Central, par exemple `https://prism-central.exemple.intra/`.
- `Integrations:Nutanix:Username` : compte de service Prism Central avec les seuls droits de lecture des machines virtuelles.
- `Integrations:Nutanix:Password` : mot de passe fourni via un gestionnaire de secrets ou la variable d’environnement protégée `Integrations__Nutanix__Password`. Vous pouvez également configurer l’URL, le compte et le mot de passe dans l’onglet Nutanix de l’administration.

Configurez Active Directory dans son onglet de `/administration` avec l’URL (`ldaps://dc01.exemple.intra:636` recommandé, ou `ldap://dc01.exemple.intra:389`), la base de recherche LDAP (par exemple `OU=Serveurs,DC=exemple,DC=intra`) et, facultativement, un compte de lecture. Si le login est renseigné, l’application effectue un bind LDAP avec ce compte ; sinon, elle utilise l’identité Windows du processus IIS. Le mot de passe saisi est protégé avec ASP.NET Core Data Protection, jamais réaffiché, et conservé si le champ reste vide. LDAP sans TLS transmet les identifiants et les données en clair : utilisez-le uniquement dans un réseau isolé et préférez LDAPS. Les options d’hôte `Integrations__ActiveDirectory__LdapServer`, `SearchBaseDn`, `Username` et `Password` restent disponibles comme repli ; fournissez les secrets via un gestionnaire de secrets ou une variable d’environnement protégée.

Pour vCenter, configurez l’URL HTTPS, le compte de service et le mot de passe dans l’onglet VMware vCenter, ou renseignez les options de l’hôte (`Integrations:VCenter:BaseUrl`, `Username` et `Password`). Accordez à ce compte uniquement les privilèges vCenter nécessaires à la lecture des machines virtuelles ; le connecteur interroge l’API REST moderne et utilise l’API de session historique si nécessaire. Le certificat HTTPS doit être approuvé par le serveur applicatif.

Pour GLPI, enregistrez un client OAuth2 autorisant le flux `password` et le scope `api`, puis un compte technique avec les droits de lecture minimaux sur l’inventaire. Vous pouvez saisir le secret client et le mot de passe dans l’onglet GLPI de l’administration (ils sont chiffrés en SQL), ou les fournir au processus via un gestionnaire de secrets / variables d’environnement protégées `Integrations__Glpi__ClientSecret` et `Integrations__Glpi__Password`. Ne les ajoutez jamais à `appsettings.json`, au dépôt ou aux journaux.

Pour MECM, configurez l’URL AdminService dans l’onglet dédié. Le connecteur utilise l’authentification Windows intégrée de l’identité qui exécute l’application ; aucun secret MECM n’est stocké. Accordez à cette identité un rôle MECM limité à la lecture des données nécessaires et activez AdminService avec un certificat HTTPS approuvé. En IIS, configurez l’authentification Windows et utilisez une identité de pool dédiée disposant des droits requis. En développement local, c’est l’identité Windows de l’utilisateur qui lance l’application qui est utilisée.

Le menu latéral gauche propose « Nouvelle réforme » (`/nouvelle-reforme`) : saisissez un numéro de dossier et un hostname pour rechercher en parallèle dans GLPI (`Computer`), MECM (`SMS_R_System`), Active Directory, DNS, vCenter (`GET /api/vcenter/vm`) et Nutanix Prism Central (`POST /api/nutanix/v3/vms/list`). vCenter et Nutanix fournissent les caractéristiques des VM en lecture seule ; Nutanix ajoute notamment UUID, état, vCPU, mémoire, nombre/capacité des disques, hyperviseur, cluster et hôte. Les résultats restent présentés par source, et les divergences, doublons, sources non configurées et erreurs sont signalés. La page `/administration` permet également de tester la lecture dans Prism Central. La recherche DNS interroge directement le hostname pour les types A, AAAA, CNAME, MX, TXT, SRV, NS, SOA, CAA, SSHFP, TLSA et NAPTR ; elle suit les cibles CNAME et recherche les PTR des adresses IP obtenues. Cela récupère les enregistrements publiés sous le nom de la machine, sans configuration particulière. Le DNS standard ne permet pas de trouver les alias inconnus d’une machine ailleurs dans la zone. Chaque recherche crée une ligne horodatée en UTC dans `InventoryLookupSnapshots`, avec le hostname et l’instantané JSON de toutes les sources ; l’interface précise si l’écriture SQL a réussi. Une fois l’aperçu vérifié, **Enregistrer la fiche brouillon** conserve également l’instantané associé à la demande dans `ReformRequests.EnrichmentSnapshotJson`. Une contrainte empêche de créer deux fiches avec le même dossier et le même hostname. L’identité de la fiche est actuellement un GUID ; la référence métier automatique et le workflow de validation complet restent à concevoir. La page `/administration` permet de tester les accès GLPI, MECM, vCenter et Nutanix et indique si AD est configuré.

Pour une démonstration sans interroger les sources réelles, utilisez le dossier `DEMO` ou le hostname `DAM`. Les recherches de démonstration successives alternent entre serveur physique et machine virtuelle, à partir d’un premier type choisi aléatoirement, et produisent des données fictives variables. La case VM est présélectionnée selon le résultat. Seul un dossier `DEMO` peut être enregistré ; une recherche `DAM` avec un autre dossier reste un aperçu non enregistrable.

### Étape 1 d’une réforme de machine virtuelle

Lors de la création d’un brouillon, cochez « Cette fiche concerne une machine virtuelle » et choisissez un délai de 0 à 30 jours. Dans « Mes brouillons », le propriétaire ayant le rôle technicien, exploitation ou administrateur confirme successivement les opérations réalisées manuellement : sauvegarde, pause de supervision, extinction, puis déplacement dans `ReformeEnCours` et ajout de la note proposée. Les confirmations sont horodatées et journalisées ; la date prévue correspond à l’heure de confirmation de l’extinction plus le délai. Elle n’est pas nécessairement l’heure réelle d’extinction si la confirmation est tardive. Aucune action, modification de note ou suppression n’est exécutée automatiquement (WorkInProgress). Les anciens brouillons (sans étapes copiées) conservent le suivi à 4 étapes d’origine. À l’enregistrement d’une nouvelle fiche, l’application copie les étapes du workflow actif correspondant au type de machine (Virtuelle ou Physique, à défaut « Tous » ; ordre alphabétique en cas d’égalité) dans `ReformRequestSteps` : les modifications ultérieures du workflow n’affectent pas les fiches existantes. Dans « Mes brouillons », chaque étape est confirmée dans l’ordre par un utilisateur autorisé (voir ci-dessous), avec horodatage, auteur et journal d’audit. Le délai d’extinction est calculé à partir de la confirmation de l’étape dont le nom contient « éteindre » ou « extinction ». Appliquez la migration du schéma avant utilisation.

Le tableau des dernières demandes indique la durée du délai VM, sa date de fin en UTC après confirmation de l’extinction et son état (en cours ou écoulé). Avant cette confirmation, la date reste en attente ; le délai ne s’applique pas aux fiches sans suivi VM. Cet affichage ne déclenche aucune action automatique.

### Workflows (administration)

Le panneau **Rôles responsables** affiche les groupes intégrés `SLM_Admin`, `SLM_Technicien`, `SLM_Exploitation`, `SLM_Demandeur` et `SLM_Validateur`. Ces associations fixes ne sont pas modifiables dans l’application ; l’existence des groupes et leurs membres doivent être vérifiés dans Windows ou Active Directory. Leur affichage n’ajoute pas de rôle sélectionnable aux nouveaux workflows.

Avant déploiement, créer ou renommer les groupes Windows/AD correspondants et vérifier leurs membres, en particulier un administrateur `SLM_Admin` ; les anciens groupes ne confèrent plus de droits. Après sauvegarde, appliquer les migrations jusqu'à `CorrectBuiltInRoleNames` : elles convertissent les affectations intégrées des workflows et fiches existants, sans modifier confirmations ni délais. Les anciennes valeurs restent reconnues comme références aux nouveaux groupes en attendant la migration. Celle-ci refuse toute collision avec un rôle personnalisé nommé comme un nouveau rôle intégré : faire résoudre les collisions par un administrateur de base de données avant déploiement, sans perdre les affectations existantes. La restauration automatique de cette migration n’est pas prise en charge ; conserver une sauvegarde.

L’onglet **Rôles responsables**, réservé aux administrateurs, permet de créer des rôles personnalisés et d’associer à chacun un compte ou groupe AD au format `DOMAINE\nom`. Le nom d’un rôle créé est immuable ; un rôle utilisé par un workflow ne peut pas être supprimé. Seuls les rôles personnalisés sont proposés dans le champ **Rôle responsable** des étapes. Appliquez la migration `AddResponsibleRoles`. La gestion des rôles est journalisée. Ces associations ne confèrent aucun droit d’administration, mais elles servent à autoriser la confirmation des étapes de workflow : un rôle associé à un compte n’autorise que ce compte, un rôle associé à un groupe autorise les membres de ce groupe présents dans le jeton Windows de l’utilisateur ; `SLM_Admin` peut confirmer toutes les étapes. Dans le formulaire d’association, le bouton **Check** vérifie dans Active Directory par `sAMAccountName` ; le préfixe de domaine n’est pas contrôlé et l’enregistrement reste possible sans vérification. Le contrôle est effectué côté serveur ; seul le propriétaire du brouillon voit la fiche dans « Mes brouillons ».

L’onglet **Workflows** de l’administration (groupe `SLM_Admin`, contrôlé aussi côté service) permet de créer, modifier, activer/désactiver et supprimer plusieurs workflows, chacun associé à un type de machine (Tous, Virtuelle, Physique). Chaque workflow contient de 1 à 30 étapes ordonnées avec nom, description, mode (manuel ou automatique, ce dernier restant en « WorkInProgress »), caractère obligatoire et groupe AD responsable. Les actions sont journalisées dans `AuditLogs`. La migration `SeedDefaultVirtualMachineWorkflow` ajoute un modèle modifiable pour l’étape 1 VM, sans modifier les brouillons existants. Le délai proposé à la création est de 15 jours, modifiable entre 0 et 30 jours. Ces définitions sont stockées dans `WorkflowDefinitions` et `WorkflowSteps` ; elles pilotent les nouvelles fiches, qui en conservent une copie (`ReformRequestSteps`). Modifier un workflow ne modifie donc pas les fiches déjà créées, et la progression du tableau de bord se base sur les étapes de chaque fiche.

Chaque workflow peut être exporté en JSON (format versionné, sans identifiants internes ni associations AD). L’import accepte un fichier UTF-8 de 128 Ko maximum et ouvre une nouvelle copie à vérifier avant enregistrement : son nom doit être unique. Les rôles personnalisés doivent exister dans l’instance de destination ; sinon, sélectionnez un rôle existant pour chaque étape concernée. Les associations aux comptes ou groupes AD sont configurées séparément et ne sont pas importées. Les anciens noms de rôles intégrés sont migrés dans les workflows enregistrés.

### SQL Server

La page d’administration affiche uniquement le serveur, la base et le mode d’authentification (jamais la chaîne complète) et propose un test en lecture seule. La connexion est lue depuis `ConnectionStrings:ServerLifecycleManager` ou la variable d’environnement `ConnectionStrings__ServerLifecycleManager` ; une connexion enregistrée dans l’administration est prioritaire au démarrage. En environnement `Development` uniquement, si aucune valeur n’est fournie, l’application utilise par défaut la même base LocalDB que les outils EF Core. En production, renseignez explicitement la connexion SQL sécurisée.

Après installation du schéma, l’authentification Windows enregistre uniquement le serveur, la base et l’option TLS, sans mot de passe ni chiffrement Data Protection, dans le fichier `database-connection.protected` du répertoire local de l’identité du processus (ou du répertoire applicatif si LocalApplicationData est indisponible). Le fichier doit rester accessible au pool et protégé contre toute modification non autorisée : sa modification peut rediriger la connexion. L’authentification SQL reste chiffrée avec Data Protection ; les anciennes configurations chiffrées restent lisibles si leurs clés sont disponibles. L’enregistrement remplace la configuration SQL précédente, sans supprimer les clés. Changer le profil du pool peut changer le chemin utilisé : conserver le fichier, ses ACL et les clés, puis vérifier leur accès après recyclage. Les secrets SMTP et des connecteurs restent dépendants des clés Data Protection, même avec l’authentification SQL Windows.

Pour un SQL Server réseau, l’application impose le chiffrement TLS et, par défaut, la validation du certificat ; l’autorité du certificat doit être approuvée par le serveur applicatif. En `Staging`, un administrateur peut explicitement désactiver la validation du certificat pour le test, la création du schéma et la connexion enregistrée. Le canal reste chiffré mais l’identité du serveur n’est pas vérifiée : les identifiants et données sont exposés à une usurpation. Réservez cette dérogation à un réseau isolé et utilisez un certificat approuvé dès que possible. En `Production` et dans les autres environnements hors `Staging`, la connexion applicative valide toujours le certificat, même si une chaîne enregistrée demande le contraire. En `Development`, la dérogation reste limitée au test.

```powershell
$env:ConnectionStrings__ServerLifecycleManager = "Server=sql01.exemple.intra;Database=ServerLifecycleManager;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
```

Une instance locale **Windows Internal Database (WID)** est également reconnue par son canal nommé local. Elle exige l’authentification Windows, utilise le transport local du named pipe (pas TLS) et doit être installée sur le même serveur que l’application. Exemple pour PowerShell :

```powershell
$env:ConnectionStrings__ServerLifecycleManager = "Server=np:\\.\pipe\MICROSOFT##WID\tsql\query;Database=ServerLifecycleManager;Integrated Security=True;Encrypt=False"
```

L’identité du processus qui exécute l’application (compte local en développement ou identité du pool IIS) doit être autorisée à se connecter à la base. Avec l’authentification Windows, c’est cette identité, et non celle de l’utilisateur du navigateur, qui effectue l’installation. Elle doit pouvoir accéder à `master`, disposer de `CREATE DATABASE` si la base n’existe pas et des droits nécessaires aux migrations ; `db_owner` dans une base existante ne confère pas `CREATE DATABASE`. WID n’est pas un remplacement général de SQL Server Express/Standard : son usage et son support sont associés aux fonctionnalités Windows qui l’installent. Avant d’y héberger la base de cette application, vérifiez que cet usage est autorisé et supporté pour votre environnement Windows ; ne réutilisez pas la base interne d’un autre rôle Windows.

#### Première installation sur SQL Server Express et IIS

1. Publiez le site en `Staging` avec un profil IIS de préproduction contenant `<EnvironmentName>Staging</EnvironmentName>`, puis vérifiez l’environnement affiché dans le bandeau. N’appliquez pas ce réglage au profil de production. Assurez-vous que l’utilisateur administrateur appartient à `SLM_Admin` et que l’identité du pool dispose des droits SQL nécessaires.
2. Dans **Administration des intégrations → Base de données**, saisissez le serveur et son instance, par exemple `serveur\SQLEXPRESS`, puis le nom de la base. Sélectionnez **Utiliser l’authentification Windows** pour utiliser l’identité du pool, sans mot de passe SQL. Le compte du navigateur et celui utilisé dans SQL Server Management Studio (SSMS) peuvent être différents.
3. Cliquez sur **Tester la connexion**. En Staging uniquement, si le certificat SQL n’est pas approuvé, la case **Ne pas vérifier le certificat SQL** permet le test et l’installation avec la dérogation décrite ci-dessus. Préférez un certificat approuvé ; hors Staging, la validation reste obligatoire.
4. Après un test réussi, cliquez sur **Créer la base et installer le schéma**. La base est créée si nécessaire, les migrations en attente sont appliquées et les paramètres sont enregistrés. Une installation réexécutée n’applique pas à nouveau les migrations déjà enregistrées.
5. Recyclez le pool IIS et vérifiez que le serveur, la base et l’état **Connecté** apparaissent toujours. Vérifiez ensuite l’enregistrement d’un brouillon. Une réponse HTTP 200 seule ne vérifie pas l’accès à SQL.

Dans SSMS, connectez-vous à la même instance que celle affichée dans l’application et actualisez **Bases de données**. Si la base n’apparaît pas, vérifiez les filtres et les droits du compte SSMS. `SELECT @@SERVERNAME, SERVERPROPERTY('InstanceName'), DB_ID(N'NomDeLaBase'), SUSER_SNAME();` aide à vérifier l’instance, la visibilité de la base et l’identité courante ; une valeur `NULL` pour `DB_ID` peut aussi résulter d’un manque de droits.

#### Diagnostic et sauvegardes

Si la création ou les migrations réussissent mais que l’enregistrement échoue avec `0x80070005`, vérifiez les droits d’écriture de l’identité du pool sur le dossier indiqué par le message ; le fichier Windows contient des paramètres non secrets mais doit être protégé contre les modifications non autorisées. Si la configuration est illisible après recyclage, vérifiez le chemin, les droits et, pour une ancienne connexion chiffrée, les clés Data Protection. Avant de modifier **Load User Profile** ou l’identité du pool, sauvegardez le fichier et les clés existants ; le chemin et l’accès peuvent changer. Ne supprimez pas les clés : elles protègent aussi les secrets SMTP et des connecteurs.

Avant une suppression de base ou une migration, réalisez et vérifiez une sauvegarde SQL Server et conservez séparément les paramètres et clés nécessaires, dans un emplacement protégé. Une copie des clés liées à Windows ou un fichier ZIP seul ne garantit pas la restauration des secrets sur une autre machine. **L’application ne propose pas encore de page d’archive ni de restauration automatique** ; préparez et testez une procédure de restauration adaptée à l’environnement cible avant de dépendre d’une sauvegarde.

Le panneau SQL affiche le serveur configuré et un état de connectivité : la connexion applicative à la base est vérifiée à l’ouverture de la page, après installation et à la demande avec **Actualiser l’état**. L’état est celui du dernier test horodaté, pas une surveillance continue. Il est distinct du test des champs du formulaire, qui vérifie la connexion à `master` pour l’installation. Si les paramètres enregistrés sont illisibles, l’état signale l’erreur au lieu d’affirmer que la connexion fonctionne.

Le journal sous les paramètres SQL affiche les démarrages et résultats des tests et installations lancés dans cette page. Il conserve au maximum 100 événements en mémoire, sans mot de passe ni chaîne de connexion, et disparaît lorsque la page est rechargée ; il ne remplace pas les journaux du serveur.

Si l’authentification SQL est nécessaire pour SQL Server classique, fournissez la chaîne de connexion complète par un gestionnaire de secrets ou l’environnement sécurisé du processus et ne la versionnez pas. Le test vérifie la connexion avec `SELECT 1`. Dans l’onglet **Base de données**, un administrateur peut appliquer explicitement les migrations EF Core ; elles créent `SmtpGatewayConfigurations`, `AuditLogs`, `ReformRequests`, `InventoryLookupSnapshots` et `IntegrationConnectorConfigurations`. Le script SQL idempotent est fourni dans `database/Scripts/InitialAdministrationSchema.sql`. `InventoryLookupSnapshots` conserve chaque collecte avec son hostname, son horodatage UTC et les résultats des six sources d’inventaire ; `ReformRequests` conserve l’instantané JSON associé au brouillon. Les autres tables métier du workflow (serveurs, validations et décommissionnement) restent à concevoir. Les migrations peuvent aussi être appliquées avec `dotnet ef database update` en configurant la chaîne de connexion dans l’environnement de la commande.

### Passerelle courriel SMTP

L’onglet **Courriel (SMTP)** de `/administration` permet aux administrateurs de configurer l’hôte, le port, l’expéditeur, le délai, TLS implicite ou STARTTLS, et l’authentification, puis de tester l’envoi à une adresse choisie. Le service `IEmailSender` utilise la configuration enregistrée. Aucune connexion SMTP en clair n’est utilisée.

Configurez d’abord la connexion SQL de façon sécurisée, testez-la dans l’onglet **Base de données**, puis appliquez le schéma avec **Créer la base et installer le schéma**. Renseignez ensuite les valeurs SMTP dans l’interface. Le mot de passe n’est jamais renvoyé au navigateur : il est chiffré par ASP.NET Core Data Protection avant stockage SQL. Un champ mot de passe vide conserve le secret déjà enregistré ; désactiver l’authentification supprime les identifiants sauvegardés. Les valeurs d’options `Email` dans `appsettings.json` ne servent que de configuration de secours si aucune ligne SMTP n’existe.

En production IIS, préservez les clés Data Protection entre redémarrages et déploiements, et protégez leur accès au même niveau que le secret SMTP. Pour plusieurs instances Web, configurez un dépôt partagé et un nom d’application identique pour les clés. Une passerelle par relais IP peut laisser les identifiants vides si elle autorise l’identité ou le serveur de l’application.

## État actuel et déploiement

Le projet cible `net10.0` et utilise Blazor Web App en mode Interactive Server ainsi que MudBlazor. SQL Server/WID dispose d’un contexte EF Core et de migrations pour SMTP, l’audit, les fiches brouillon et l’historique horodaté des recherches d’inventaire. L’administration est organisée par inventaire, base de données et courriel, et reste protégée par le groupe `SLM_Admin` hors Development.

Le modèle détaillé des serveurs, le workflow de validation, les autres données métier, le stockage des pièces jointes et le déploiement de production sur IIS restent à finaliser. Ne pas exposer cette version de démarrage comme application intranet de production avant leur configuration et validation.

## Technologies prévues

- .NET 10 et C#
- Blazor Web App, Interactive Server
- MudBlazor
- Entity Framework Core 10 et Microsoft SQL Server
- Authentification Windows / Active Directory
- Hébergement cible : IIS sur Windows Server 2025
