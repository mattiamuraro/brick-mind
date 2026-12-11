# BrickmindWeb

This project was generated using [Angular CLI](https://github.com/angular/angular-cli) version 21.2.6.

## Development server

To start a local development server, run:

```bash
ng serve
```

Once the server is running, open your browser and navigate to `http://localhost:4200/`. The application will automatically reload whenever you modify any of the source files.

## Project structure

```
src/
├── styles.scss            global stylesheet: only imports the partials below
├── styles/                design tokens (light/dark theme), breakpoints, forms, buttons, list pages…
└── app/
    ├── core/              app-wide services with no UI (auth, http, notifications, storage, theme)
    ├── layout/            authenticated shell (top bar, mobile menu) and toast host
    ├── shared/ui/         reusable presentational components (theme toggle, view toggle, pagination…)
    └── features/          one folder per area (auth, home, sets, playground), lazily loaded
```

- **Responsive**: mobile first. Component styles can use the shared breakpoints with
  `@use 'breakpoints' as bp;` and `@include bp.down(md) { … }` (`src/styles` is on the Sass include path).
- **Theme**: colours are CSS custom properties defined in `src/styles/_tokens.scss` for both themes. The
  user's choice is stored in `localStorage` (`bm.theme`) by `core/theme/theme.ts` and applied as
  `data-theme` on `<html>`; without a choice the app follows the OS setting. Use the tokens, never
  hard-coded colours, so both themes keep working.
- **Icons**: `public/favicon.svg` is the source of the logo. After changing it, regenerate the raster icons
  (`favicon.ico`, `apple-touch-icon.png`, manifest icons) with `node scripts/generate-icons.mjs`.

## Code scaffolding

Angular CLI includes powerful code scaffolding tools. To generate a new component, run:

```bash
ng generate component component-name
```

For a complete list of available schematics (such as `components`, `directives`, or `pipes`), run:

```bash
ng generate --help
```

## Building

To build the project run:

```bash
ng build
```

This will compile your project and store the build artifacts in the `dist/` directory. By default, the production build optimizes your application for performance and speed.

## Running unit tests

To execute unit tests with the [Vitest](https://vitest.dev/) test runner, use the following command:

```bash
ng test
```

## Running end-to-end tests

End-to-end and accessibility tests use [Playwright](https://playwright.dev/) with
[axe-core](https://github.com/dequelabs/axe-core) (WCAG 2.1 A/AA). The API is mocked in the browser
(`e2e/support/api.ts`), so neither the backend nor Docker is needed: Playwright starts `ng serve` on port 4300.

```bash
npx playwright install chromium   # first time only
npm run e2e
```

## Additional Resources

For more information on using the Angular CLI, including detailed command references, visit the [Angular CLI Overview and Command Reference](https://angular.dev/tools/cli) page.
