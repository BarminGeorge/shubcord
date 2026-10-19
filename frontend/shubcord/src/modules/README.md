# Modules

This directory contains feature modules following Feature-Sliced Design architecture.

## Structure

Each module should contain:
- `features/` - User-facing features and scenarios
- `pages/` - Page components for routing
- `entities/` - Module-specific business entities (optional)

## Example Module Structure

```
modules/
└── auth/
    ├── features/
    │   └── sign-in/
    │       ├── ui/
    │       │   └── SignInForm.tsx
    │       └── index.ts
    ├── pages/
    │   └── sign-in/
    │       ├── ui/
    │       │   └── SignInPage.tsx
    │       └── index.ts
    └── index.ts
```

## Guidelines

- Keep modules independent and self-contained
- Export public API through index.ts files
- Follow kebab-case for folder names
- Follow PascalCase for React component files
