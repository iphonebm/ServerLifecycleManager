# Préproduction IIS

## Périmètre

Le dépôt contient `scripts/Install-SLM-StagingServer.ps1`, une adaptation prudente du script externe de préparation pour un serveur Windows autonome neuf en groupe de travail. Elle crée un site IIS HTTPS, un pool, des groupes locaux, une règle de pare-feu ciblée et une base SQL locale avec un accès pour le pool. Elle ne crée ni domaine Active Directory ni DNS.

**Ce script n'a pas encore été validé de bout en bout sur Windows Server.** Testez-le d'abord sur une VM isolée avec instantané et sauvegardes. Il ne formate pas le serveur, ne supprime pas les ressources existantes et ne les remplace pas : utilisez des noms libres. Une erreur peut laisser des ressources partiellement créées ; inspectez-les avant toute reprise et ne supprimez rien sans vérifier son propriétaire.

### Prérequis et exécution

- Installer IIS avec Windows Authentication et la console IIS, puis le Hosting Bundle ASP.NET Core 10, ainsi qu'une instance SQL Server Express locale démarrée. Utiliser des médias officiels vérifiés et traiter tout redémarrage requis. Le compte exécutant le script doit être administrateur Windows et disposer des droits SQL nécessaires pour créer base, login et utilisateur.
- Publier l'application dans un dossier dédié ; le `web.config` publié doit contenir `ASPNETCORE_ENVIRONMENT=Staging`. Installer dans `LocalMachine\My` un certificat HTTPS avec clé privée, valable, approuvé par les clients et dont le SAN correspond au nom DNS. Configurer la résolution du nom et vérifier l'accès réseau en dehors du script.
- Le script crée une règle entrante HTTPS pour les adresses IP ou sous-réseaux CIDR explicitement fournis. D'autres règles de pare-feu peuvent aussi autoriser le trafic : les auditer séparément. Isoler le serveur pendant la préparation ; le script ne limite pas Web Deploy ni SQL Server.
- Exécuter Windows PowerShell 5.1 en administrateur. Exemple à adapter, avec des adresses et un certificat propres à l'environnement :

```powershell
.\scripts\Install-SLM-StagingServer.ps1 `
    -HostName 'slm-staging.exemple.intra' `
    -CertificateThumbprint '0123456789ABCDEF0123456789ABCDEF01234567' `
    -PublishedPath 'C:\Sites\SLM-Staging' `
    -AllowedRemoteAddress '192.0.2.0/24' `
    -WhatIf
```

`-WhatIf` exécute les contrôles préalables, y compris une connexion SQL de lecture, sans créer de ressources. Après examen du plan et des prérequis, relancer sans `-WhatIf` et confirmer. Le script refuse tout site, pool, base, login, règle nommée ou liaison HTTPS sur le port déjà présent ; il ne réconcilie pas une installation partielle. Les groupes déjà présents sont conservés sans changement de membres. Aucun utilisateur n'est ajouté automatiquement à `SLM_Admin`.

La base créée est vide et l'identité virtuelle du pool reçoit `db_owner` dans cette base, pas `CREATE DATABASE` au niveau serveur. La connexion locale SQL utilisée par le script chiffre le transport mais ne vérifie pas le certificat : réserver cette étape au serveur isolé. Dans l'application, configurer ensuite la connexion Windows vers l'instance et la base créées, tester et appliquer explicitement les migrations. Réduire les droits selon les besoins d'exploitation. Vérifier également l'écriture du fichier SQL, les clés Data Protection, l'accès administrateur, le recyclage et l'enregistrement d'un brouillon.

Le script ne télécharge ni n'installe IIS, SQL Express, le Hosting Bundle ou Web Deploy ; il ne modifie ni WMSvc ni les liaisons HTTP.sys de Web Deploy. La publication distante, les restrictions du port 8172, la délégation IIS et la persistance des clés Data Protection restent à configurer et tester séparément. Aucun certificat auto-signé n'est créé automatiquement. Les adresses, comptes et secrets réels ne doivent pas être incorporés au dépôt.

## Points à corriger dans l'ancien script externe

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

Le nouveau script exige un nom DNS `HostName`, un certificat existant et des adresses ou sous-réseaux autorisés. Aucune adresse réelle de l'environnement n'est préremplie. Les adresses du certificat ne constituent pas une restriction réseau.

Utiliser `Staging` pour la préproduction, jamais `Development` sur un serveur exposé : en développement une identité fictive reçoit les droits administrateur. Ne pas interpréter le succès de publication comme une vérification d'accès.

Pour conserver `Staging` lors de la publication IIS depuis Visual Studio, ajouter `<EnvironmentName>Staging</EnvironmentName>` dans le `PropertyGroup` du profil `.pubxml` de préproduction. Le SDK génère alors la variable `ASPNETCORE_ENVIRONMENT` dans le `web.config` publié. Les profils `.pubxml` sont locaux et ignorés par Git : reproduire ce réglage sur chaque poste de publication, sans versionner les adresses ni les identifiants. Ne pas appliquer ce réglage au profil de production. Vérifier le `web.config` et l'environnement affiché dans le bandeau après publication ; des variables configurées ailleurs peuvent entrer en conflit.

Dans l'onglet **Base de données**, un administrateur peut tester la connexion puis créer la base et installer les migrations. En `Staging` seulement, la case de certificat non vérifié permet également cette installation et enregistre la dérogation pour la connexion de l'application. TLS reste actif, mais l'identité du serveur n'est pas vérifiée : limiter cette option à un réseau isolé et préférer un certificat approuvé. La connexion applicative valide toujours le certificat hors `Staging`. Les commandes EF en ligne de commande continuent à exiger un certificat approuvé.

Avec l'authentification Windows, SQL Server voit l'identité du pool IIS, pas celle de l'utilisateur du navigateur. Cette identité doit pouvoir se connecter à `master`, disposer de `CREATE DATABASE` si la base n'existe pas et des droits nécessaires pour appliquer les migrations. Le rôle `db_owner` dans une base existante ne confère pas `CREATE DATABASE` au niveau serveur. Réduire les droits après installation selon les besoins d'exploitation.

Après un test réussi, choisir l'authentification Windows et lancer l'installation enregistre serveur, base et option TLS sans mot de passe ni clé Data Protection. Le fichier reste prioritaire sur la variable d'environnement et doit être conservé hors publication, lisible par le pool et modifiable uniquement par les comptes autorisés. Le chemin dépend de LocalApplicationData de l'identité du processus ; si le profil ou l'identité change, sauvegarder et vérifier l'emplacement et les droits avant et après le recyclage. L'authentification SQL et les secrets SMTP/connecteurs nécessitent toujours des clés Data Protection persistantes. Les anciens paramètres chiffrés nécessitent leurs clés jusqu'à leur remplacement explicite ; ne pas supprimer ces clés.

Si l'installation réussit mais que l'enregistrement de la connexion échoue, le journal indique si la protection des données ou l'écriture a échoué. Pour l'écriture, il affiche le dossier effectivement utilisé : `ServerLifecycleManager` sous le dossier LocalApplicationData de l'identité du processus, ou sous le dossier de l'application si ce chemin est indisponible. Identifier le pool dans IIS, puis son identité dans ses paramètres avancés ; autoriser uniquement cette identité et les administrateurs nécessaires à modifier ce dossier et protéger son contenu. Vérifier également l'espace disque. Pour une erreur de protection, examiner les journaux Data Protection et vérifier que les clés sont persistantes et accessibles à cette même identité. Ne pas supprimer ni remplacer les clés existantes : les paramètres SQL et les autres secrets chiffrés en dépendent. Si le profil ou l'identité du pool doit changer, préserver et tester l'accès aux clés et au fichier existants avant le changement. Après correction, retester et relancer l'installation ; les migrations déjà appliquées ne sont pas rejouées.

## Vérifications avant utilisation

1. Installer IIS, l'authentification Windows, le Hosting Bundle .NET 10 et Web Deploy à partir de médias vérifiés ; redémarrer si nécessaire. Configurer HTTPS et une restriction réseau adaptée pour le site et le service de publication.
2. Configurer la chaîne `ConnectionStrings__ServerLifecycleManager` de façon persistante et protégée, ou utiliser la configuration SQL de l'administration ; vérifier l'identité SQL réellement utilisée. Attention : une configuration SQL précédemment enregistrée par l'application peut remplacer la chaîne de l'environnement au démarrage.
3. Appliquer explicitement les migrations EF Core après sauvegarde et vérification des droits. Les scripts SQL et l'administration sont décrits dans le README ; la création d'une base vide ne suffit pas.
4. Publier l'application, puis vérifier la réponse HTTPS avec un certificat approuvé, l'authentification Windows, l'accès d'un administrateur et le refus d'un utilisateur non autorisé. Tester la lecture et l'écriture SQL, les connecteurs configurés et les journaux.
5. Recycler le pool et republier ; vérifier que la configuration et les secrets restent lisibles. Documenter les droits effectifs, sauvegardes, règles de pare-feu et opérations de reprise avant de considérer la préproduction prête.

Ces opérations doivent être adaptées et validées par un administrateur sur le serveur cible ; elles ne constituent pas une procédure automatisée validée de bout en bout.
