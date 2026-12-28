# End-to-end tests

These tests drive the console in a real browser against a running master and two workers. They cover every page and the main operations: signing in, tasks, delayed tasks, nodes, users, settings and logs.

> Use a database made for testing. The tests create and delete tasks, nodes and users, change settings and clear logs.

## Running them

1. Start a published master and two workers named `worker1` and `worker2` on this machine, with an empty database (see the README in the repository root).
2. In `frontend/`, run:

```shell
npm ci
npm run e2e
```

`npm run e2e -- tasks` runs only `tasks.spec.ts`. `missed.spec.ts` waits until a task has fallen behind by `NodeSetting:MaxLateSeconds`; start `worker1` with `NodeSetting__MaxLateSeconds=5` to save a minute. The tests use the installed Microsoft Edge, so no browser is downloaded.

## Settings

| Environment variable | Default | Description |
| --- | --- | --- |
| `E2E_URL` | `http://127.0.0.1:30000` | Address of the master |
| `E2E_USER`, `E2E_PASSWORD` | `admin`, `e2e-password` | Account to sign in with. If it still has the initial password `111111`, the tests change it to this one first |
| `E2E_CHANNEL` | `msedge` | Browser: `msedge` or `chrome` |
| `E2E_TARGET_PORT` | `31999` | Port of a small HTTP server the test tasks call; the port 1000 above it receives the test mail |
| `E2E_SCREENSHOTS` | `e2e/screenshots` | Where the screenshots go |
| `E2E_OUTPUT` | `test-results` | Where traces of failed tests go |

To test several databases at once, start one master with its workers for each and give every run its own `E2E_URL`, `E2E_TARGET_PORT`, `E2E_SCREENSHOTS` and `E2E_OUTPUT`.

## Screenshots

`pages.spec.ts` opens every page at desktop, wide screen and phone size and saves it to `e2e/screenshots/desktop`, `e2e/screenshots/wide` and `e2e/screenshots/mobile`. Git ignores them.
