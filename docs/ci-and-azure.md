# StockPilot delivery guide

The [GitHub Actions workflow](../.github/workflows/stockpilot-ci-cd.yml) runs from the StockPilot repository root. The .NET solution and Dockerfile are at the root and the React application is in `frontend/`.

1. Open a pull request against `main` or `master`. Review the files before publishing. Exclude credentials, database dumps and local settings.
2. In GitHub, open **Actions → StockPilot CI and delivery**. Pull requests and pushes to the target branches run validation. Once the workflow is on the default branch, **Run workflow** with the deployment option unchecked also runs validation.
3. Inspect **.NET 10 and database tests** and **React lint and production build**. The jobs run in parallel. The backend uses temporary SQLite files, then runs the suite again with a PostgreSQL 17 service. HTTP integration tests create their own databases. The concurrency fixture stays on SQLite.
4. Download **stockpilot-test-reports** for the TRX reports. If either job fails, the image job is skipped. When both pass, Docker builds the application, runs it with a second empty database and checks both health endpoints, the React shell and the signed-out API response.

To reproduce the container check from the StockPilot folder with Docker Desktop running, use

```sh
docker build -t stockpilot:local .
bash scripts/smoke-container.sh stockpilot:local
```

The script creates temporary containers and a private network. It publishes the app only on loopback and removes the temporary resources when it exits.

## Publish a version

Pushing a tag such as `stockpilot-v1.0.0` runs the checks and publishes the tested image as `ghcr.io/<owner>/stockpilot:1.0.0` and `:latest`. A tag alone does not deploy. GitHub Packages must grant the repository permission to write the package. Check package visibility before releasing. Keep the immutable digest from the run summary for rollback.

## Optional Azure staging

This workflow updates an existing Azure Container App. Provisioning the app, database and supporting infrastructure is separate and may incur charges. Use a dedicated staging database and test data. Do not connect it to your development or production database.

1. Prepare one externally accessible HTTPS Container App with one container, ingress target port **8080**, single-revision mode and a startup allowance for EF migrations. Configure a readiness probe on `/health/ready`. Start with one replica because StockPilot runs background jobs and migrations. For private GHCR images, configure a registry pull credential on the app using a secret with package read access. Keep that credential out of Git.
2. Configure the app's runtime settings before deploying. Use a Container Apps secret reference for `ConnectionStrings__StockPilotDb` with a TLS-enabled PostgreSQL connection and a staging user that can migrate the auth and inventory schemas. Set `Frontend__BaseUrl` to the external HTTPS origin. Use a separate bootstrap admin email and secret password. Configure SMTP for account emails. Leave Stripe keys unset for demo checkout. Never supply live keys. Persist and protect ASP.NET Core Data Protection keys before relying on sessions or token links across revisions.
3. Create a GitHub environment named **azure-staging**. Restrict it to the default branch and add a required reviewer where available. Protect the workflow and default branch. Grant an Azure deployment identity access only to the staging app. Follow [Microsoft's GitHub OIDC guide](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure-openid-connect) to establish a federated credential for subject `repo:Sheulydsp/StockPilot:environment:azure-staging` and audience `api://AzureADTokenExchange`.
4. Set these GitHub **environment variables**. The workflow does not use a long-lived Azure client secret.

| Variable | Value |
| --- | --- |
| AZURE_CLIENT_ID | Deployment identity client ID |
| AZURE_TENANT_ID | Microsoft Entra tenant ID |
| AZURE_SUBSCRIPTION_ID | Staging subscription ID |
| AZURE_RESOURCE_GROUP | Resource group containing the app |
| AZURE_CONTAINER_APP | Staging Container App name |

5. Back up the staging database and note the previous image digest. Open **Actions → StockPilot CI and delivery → Run workflow**, select the default branch and check **Publish the tested image and deploy to Azure staging**. This publishes a commit-tagged image before the environment approval. Only the Azure job requests an OIDC token. The job updates the app by digest, checks the ready revision's image and calls the public readiness endpoint.
6. Check the run summary and the staging site. Verify sign-in and a demo order. If verification fails after the update, inspect app logs and revisions. There is no automatic rollback. Restore a known compatible image with [az containerapp update](https://learn.microsoft.com/en-us/cli/azure/containerapp#az-containerapp-update). Reverting an image does not undo database migrations.

## Portfolio evidence

After a successful GitHub run, link the workflow and capture the job graph and test counts. After a successful Azure run, keep the revision and health-check evidence. Redact account identifiers and secrets. Describe only the stages you actually ran.
