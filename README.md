# Murmure

[Accéder à Murmure](https://murmure.lontsihomes.com/) · Messagerie privée pour navigateur et mobile

Ce dépôt présente le code de mon projet personnel. Il contient le client Angular, l’API et les tests. Le déploiement et la configuration de production sont gérés séparément.

## Parcours du code

- **[Interface Angular et TypeScript](src/murmure-web/src/app)** — conversations, pièces jointes, messages vocaux et appels audio et vidéo.
- **[Chiffrement](src/murmure-web/src/app/crypto-core.mjs)** — chiffrement et déchiffrement des messages côté navigateur avec OpenPGP.
- **[API ASP.NET Core](src/Murmure.Api/Controllers)** — gestion des comptes, des contacts et des conversations. Les données sont stockées dans SQL Server avec Entity Framework Core.
- **[Temps réel](src/Murmure.Api/Hubs)** — SignalR transporte les événements et la signalisation des appels. WebRTC transporte les flux audio et vidéo.
- **[Tests xUnit](tests/Murmure.Api.Tests)** — règles métier, autorisations et configuration des services.

## Lancer une instance de développement

Sous Windows, prévoir le SDK .NET 11, Node.js 22.12 ou ultérieur compatible Angular 21, npm et une instance SQL Server Express locale. Depuis la racine dans PowerShell, utiliser une base de développement dédiée. Les migrations sont appliquées au démarrage.

```powershell
$env:ConnectionStrings__DefaultConnection = 'Server=.\SQLEXPRESS;Database=MurmureDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet test --solution Murmure.slnx
.\scripts\start-local.ps1
```

Ouvrir http://localhost:5278. Les services externes de courriel, de notifications Web Push et de relais TURN nécessitent leur propre configuration. Ne jamais enregistrer de secrets dans Git.
