# Interface Angular de Murmure

Lire le README à la racine pour lancer l'application complète. `npm run build` compile l'interface ; `scripts/start-local.ps1` la sert avec .NET sur la même origine.

- `src/app/app.ts` : état de l'interface, appels API et événements SignalR.
- `src/app/app.html` : écrans et formulaires.
- `src/app/app.css` et `src/styles.css` : présentation responsive.
- `src/app/crypto-core.mjs` : opérations OpenPGP, partagées avec les vérifications Node.
- `src/app/vault.ts` : stockage local des clés et empreintes.
- `src/app/models.ts` : formes des données TypeScript.

Les signaux Angular (`signal`) déclenchent la mise à jour de l'écran quand les données changent. Les formulaires utilisent `ngModel` pour relier la saisie à l'état du composant.

Aucune suite xUnit ou Playwright n'est intégrée. Les dépendances transitives de compilation tar, glob, minimatch et css-what sont fixées par overrides à des versions corrigées ; leur compatibilité a été contrôlée par compilation.
