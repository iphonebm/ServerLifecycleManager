# Server Lifecycle Manager

Application intranet de gestion des demandes de réforme de serveurs.

## Prérequis

- Windows 10/11 ou Windows Server compatible.
- SDK .NET 10 installé (`dotnet --list-sdks` pour vérifier).
- Visual Studio 2026 avec la charge de travail ASP.NET et développement Web, ou un terminal PowerShell.
- Accès Internet ou à une source NuGet configurée pour restaurer les packages.

SQL Server et IIS ne sont pas nécessaires pour lancer l’application en local. L’authentification Windows est configurée pour protéger l’administration ; l’accès à `/administration` requiert une session Windows et l’appartenance au groupe `SRVREF_ADMIN`. La connexion SQL Server peut être configurée et testée depuis l’administration ; le modèle de données et les migrations restent à créer.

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

## Connexions GLPI et MECM

La page `/administration` permet aux membres du groupe Windows/AD `SRVREF_ADMIN` de tester les connecteurs en lecture seule. La page n’affiche et ne conserve aucun secret. Les deux connecteurs sont configurés sur l’hôte ; les URL et identifiants doivent être renseignés avant de lancer les tests. Sur un poste hors domaine ou avec un compte qui n’appartient pas à ce groupe, l’administration restera inaccessible.

Dans `src/ServerLifecycleManager.Web/appsettings.json`, renseignez les paramètres non secrets :

- `Integrations:Glpi:BaseUrl` : URL racine GLPI, par exemple `https://glpi.exemple.intra/`.
- `Integrations:Glpi:ClientId` et `Integrations:Glpi:Username` : client OAuth2 et compte technique GLPI.
- `Integrations:Mecm:AdminServiceUrl` : URL AdminService, par exemple `https://smsprovider.exemple.intra/AdminService`.

Pour GLPI, enregistrez un client OAuth2 autorisant le flux `password` et le scope `api`, puis un compte technique avec les droits de lecture minimaux sur l’inventaire. Fournissez le secret client et le mot de passe au processus via la configuration protégée de l’hôte, sous les noms `Integrations__Glpi__ClientSecret` et `Integrations__Glpi__Password`. Ne les ajoutez jamais à `appsettings.json`, au dépôt ou aux journaux.

Pour MECM, le connecteur utilise l’authentification Windows intégrée de l’identité qui exécute l’application. Accordez à cette identité un rôle MECM limité à la lecture des données nécessaires et activez AdminService avec un certificat HTTPS approuvé. En IIS, configurez l’authentification Windows et utilisez une identité de pool dédiée disposant des droits requis. En développement local, c’est l’identité Windows de l’utilisateur qui lance l’application qui est utilisée.

L’interface vérifie l’authentification GLPI et un accès de lecture à `Computer`, puis l’accès MECM à `SMS_Site`. Elle n’importe ni ne synchronise encore les serveurs : cela nécessitera la définition et la validation du modèle d’inventaire et des règles de rapprochement GLPI/MECM.

### SQL Server

La page d’administration affiche uniquement le serveur, la base et le mode d’authentification (jamais la chaîne complète) et propose un test en lecture seule. La connexion est lue depuis `ConnectionStrings:ServerLifecycleManager` ou la variable d’environnement `ConnectionStrings__ServerLifecycleManager`.

Pour un SQL Server réseau, l’application impose le chiffrement TLS et la validation du certificat ; l’autorité du certificat doit être approuvée par le serveur applicatif :

```powershell
$env:ConnectionStrings__ServerLifecycleManager = "Server=sql01.exemple.intra;Database=ServerLifecycleManager;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
```

Une instance locale **Windows Internal Database (WID)** est également reconnue par son canal nommé local. Elle exige l’authentification Windows, utilise le transport local du named pipe (pas TLS) et doit être installée sur le même serveur que l’application. Exemple pour PowerShell :

```powershell
$env:ConnectionStrings__ServerLifecycleManager = "Server=np:\\.\pipe\MICROSOFT##WID\tsql\query;Database=ServerLifecycleManager;Integrated Security=True;Encrypt=False"
```

L’identité du processus qui exécute l’application (compte local en développement ou identité du pool IIS) doit être autorisée à se connecter à la base. WID n’est pas un remplacement général de SQL Server Express/Standard : son usage et son support sont associés aux fonctionnalités Windows qui l’installent. Avant d’y héberger la base de cette application, vérifiez que cet usage est autorisé et supporté pour votre environnement Windows ; ne réutilisez pas la base interne d’un autre rôle Windows.

Si l’authentification SQL est nécessaire pour SQL Server classique, fournissez la chaîne de connexion complète par un gestionnaire de secrets ou l’environnement sécurisé du processus et ne la versionnez pas. À ce stade, le test vérifie la connexion et exécute `SELECT 1` ; il ne crée pas le schéma métier et aucun repository n’utilise cette connexion.

### Passerelle courriel SMTP

La page d’administration permet aussi d’envoyer un courriel de test à une adresse choisie. Le service réutilisable `IEmailSender` est disponible pour les futurs avis du workflow. L’envoi exige STARTTLS ou TLS implicite ; aucune connexion SMTP en clair n’est utilisée.

Configurez les paramètres non secrets dans `src/ServerLifecycleManager.Web/appsettings.json` ou dans la configuration de l’hôte :

- `Email:Host`, `Email:Port` (587 par défaut), `Email:UseSslOnConnect` (`false` pour STARTTLS, `true` pour TLS implicite).
- `Email:SenderAddress`, `Email:SenderName` et `Email:TimeoutSeconds` (15 secondes par défaut).
- Si la passerelle exige une authentification, définissez `Email:Username` et `Email:Password` ensemble. Fournissez le mot de passe par variable d’environnement `Email__Password` et l’identifiant par `Email__Username` ; ne placez aucun secret dans le dépôt.

Exemple PowerShell pour la session en cours :

```powershell
$env:Email__Host = "smtp.exemple.intra"
$env:Email__Port = "587"
$env:Email__UseSslOnConnect = "false"
$env:Email__SenderAddress = "srvref@exemple.intra"
$env:Email__SenderName = "Server Lifecycle Manager"
```

Si l’authentification est requise, définissez également `Email__Username` et `Email__Password` à partir du gestionnaire de secrets de l’environnement (ne collez pas le mot de passe dans le terminal ou dans un script versionné).

Sur IIS, définissez ces paramètres dans l’environnement sécurisé du processus/pool et redémarrez l’application après modification. Une passerelle par relais IP peut laisser les identifiants vides si elle est configurée pour autoriser l’identité ou le serveur de l’application.

## État actuel et déploiement

Le projet cible `net10.0` et utilise Blazor Web App en mode Interactive Server ainsi que MudBlazor. Le tableau de bord reste une interface initiale et n’est pas encore connecté à SQL Server. La page d’administration des intégrations est protégée par le groupe `SRVREF_ADMIN`.

Le déploiement de production sur IIS, le modèle de données SQL Server, les migrations et le stockage des pièces jointes restent à finaliser. Ne pas exposer cette version de démarrage comme application intranet de production avant leur configuration et validation.

## Technologies prévues

- .NET 10 et C#
- Blazor Web App, Interactive Server
- MudBlazor
- Entity Framework Core 10 et Microsoft SQL Server
- Authentification Windows / Active Directory
- Hébergement cible : IIS sur Windows Server 2025
