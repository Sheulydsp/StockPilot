# StockPilot lab 1 · Docker Compose

## Start here

Open Docker Desktop. In a terminal at the StockPilot repository root, run these commands on the first setup.

```sh
bash scripts/init-compose.sh
docker compose up -d --build
docker compose ps
```

The script creates a private `.env` file once. The file stays outside Git and the Docker build context. Keep it with the local demo. Changing an initial password in the file does not reset an existing database or admin account.

Open [StockPilot](http://localhost:8080) after [readiness](http://localhost:8080/health/ready) says Healthy. Sign in with the email and password in `.env`. On macOS, use `open -e .env` to view them locally. Do not share this file. If you also run the development site in the same browser, use a private window to keep sign-in cookies separate.

## Follow a request

```text
Mac browser → localhost:8080 → app (React and ASP.NET Core)
                                ↓ db:5432
Mac DBeaver → localhost:5433 → db (PostgreSQL 17) → stockpilot-data
```

- The [Dockerfile](../Dockerfile) builds the StockPilot image. The [Compose file](../compose.yaml) starts two services from two images. The built React files are served by ASP.NET Core.
- Compose gives the services a network. The app connects to the database using the service name db. Inside the app container, localhost refers to the app container itself.
- A port mapping puts the Mac port on the left and the container port on the right. Both host ports bind to loopback only.
- In DBeaver, create a separate PostgreSQL connection using localhost, port 5433, database StockPilot, user stockpilot and the STOCKPILOT_DB_PASSWORD value from .env. Your existing connection on 5432 stays separate.
- The demo starts with sample data. It uses demo checkout without Stripe. Development email previews appear in app logs, so keep the logs private.

## Practice stopping and starting

Run these one at a time from the StockPilot folder.

| Command | What to observe |
| --- | --- |
| `docker compose images` | The images used by this project |
| `docker compose ps` | Running containers and port mappings |
| `docker compose stop app` | The website stops while PostgreSQL stays available |
| `docker compose ps -a` | The stopped app container is still present |
| `docker compose start app` | The same app container starts again |
| `docker compose down` | Compose removes the containers and network, keeping named volumes |
| `docker compose up -d` | Containers are recreated using the existing volumes |
| `docker compose up -d --build` | Rebuild after changing source code |

Try adding a sample product and checking that it survives down and up. Avoid the -v option with down because it removes the database and authentication key volumes. The database volume is persistent storage, not a backup.

## Next lessons

**GitHub Actions.** Find the Compose validation step in the [workflow](../.github/workflows/stockpilot-ci-cd.yml). It checks the configuration using generated credentials. The smoke test runs the built image with an isolated, disposable database. GitHub uses its own runner and has no access to your Mac's demo database.

**Azure.** The [staging guide](ci-and-azure.md) shows how the tested application image can run on Azure Container Apps. The cloud app needs a separately configured PostgreSQL connection. Your local volume stays on your Mac. The normal validation workflow does not deploy to Azure.

## Portfolio demo

From the StockPilot folder, use the same local .env setup as the regular Compose lab.
Run `docker compose -f compose.demo.yaml up -d --build` and open http://localhost:8081
in a private window to keep localhost sign-in cookies separate. Sign in with the
bootstrap admin email and password from .env.

The stockpilot-demo project uses separate PostgreSQL and key volumes. The sample
catalogue, fictional customers (without passwords), sales, purchase orders, expenses
and returns load once on an empty catalogue. Dates are relative to the first run.
The demo requires Development, Demo__Enabled=true and the StockPilotDemo database.
It does not simulate Stripe payments or create product photos.

Use `docker compose -f compose.demo.yaml stop` to stop the demo and
`docker compose -f compose.demo.yaml start` to resume it.
