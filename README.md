# Server Lifecycle Manager

Application intranet de gestion des demandes de réforme de serveurs.

## Prérequis

- Windows 10/11 ou Windows Server compatible.
- SDK .NET 10 installé (`dotnet --list-sdks` pour vérifier).
- Visual Studio 2026 avec la charge de travail ASP.NET et développement Web, ou un terminal PowerShell.
- Accès Internet ou à une source NuGet configurée pour restaurer les packages.

SQL Server, Active Directory et IIS ne sont pas nécessaires pour lancer le socle actuel : ces intégrations ne sont pas encore configurées dans l’application.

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

## État actuel et déploiement

Le projet cible `net10.0` et utilise Blazor Web App en mode Interactive Server ainsi que MudBlazor. Le tableau de bord est une interface initiale ; il ne se connecte pas encore à une base de données et ne fournit pas de fonctionnalités métier opérationnelles.

Le déploiement en production sur IIS, l’authentification Windows/Active Directory, la configuration SQL Server et le stockage des pièces jointes restent à mettre en place. Ne pas exposer cette version de démarrage comme application intranet de production avant leur configuration et validation.

## Technologies prévues

- .NET 10 et C#
- Blazor Web App, Interactive Server
- MudBlazor
- Entity Framework Core 10 et Microsoft SQL Server
- Authentification Windows / Active Directory
- Hébergement cible : IIS sur Windows Server 2025
