# Publishing

[Back to index](index.md)

These docs live in `docs/` as plain Markdown. They are written so the same files can be published later without a rewrite.

Do not deploy a public wiki or docs site unless the user asks.

## Read in the repo

The entry point is [docs/index.md](index.md). Relative links such as `[Harness](harness.md)` work on GitHub and in any Markdown viewer.

The repo [README](../README.md) points at that index.

## GitHub wiki

The repository already has the wiki feature enabled. Publishing is a copy, not a rewrite:

1. Export wiki-shaped files:

   ```bash
   dotnet run --project src/Antrax.Cli -- export-wiki
   ```

   This writes `logs/wiki-export/`, including `Home.md` from `docs/index.md`. The command does not push.

2. When asked to publish, clone the wiki remote and copy the export:

   ```bash
   git clone git@github.com:LuizFelipeM/antrax.wiki.git
   cp logs/wiki-export/*.md antrax.wiki/
   ```

3. In the wiki clone, commit and push. GitHub wiki uses `Home.md` as the landing page. Other pages keep the same names as `docs/*.md`.

Keep wiki page names equal to the Markdown filenames (minus `.md`, except `Home`) so links stay stable.

## Static docs site

The same `docs/` folder can feed MkDocs, Docsify, or another static generator:

- Docs root: `docs/`
- Landing page: `index.md`
- Nav: the table in `index.md`

Example MkDocs config, if a site is requested later:

```yaml
site_name: Antrax
docs_dir: docs
nav:
  - Home: index.md
  - Game concept: game-concept.md
  - Architecture: architecture.md
  - Two-player session: two-player-session.md
  - Session up to 3v3: session-up-to-3v3.md
  - Contract and seams: contract-and-seams.md
  - Lobby: lobby.md
  - Match reconnect: reconnect.md
  - Client lobby: client-lobby.md
  - Packages: packages.md
  - Server Docker image: docker.md
  - Match and round phases: match-and-round-phases.md
  - Isometric arena: isometric-arena.md
  - Round objective: round-objective.md
  - Combat, input, and death: combat-input-death.md
  - Character skills: character-skills.md
  - Economy and item store: economy-and-item-store.md
  - Match HUD: match-hud.md
  - Harness: harness.md
  - Commit guardrails: commits.md
  - Developer CLI: cli.md
  - Code review: code-review.md
  - Publishing: publishing.md
```

No site generator is installed now. Adding one is a later deploy step, not a docs rewrite.

## Rules that keep publishing cheap

- Use relative Markdown links between pages
- Keep one topic per page
- Put the index in `docs/index.md`
- Avoid HTML-only layout and wiki-specific macros
- Update the index table when adding a page
