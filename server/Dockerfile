# Build context is the server/ directory: `docker build -t quick-procent-api server`

# --- build ------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, on the project files alone, so dependency downloads are cached
# across source-only changes.
COPY API/API.csproj API/
COPY DataAccess/DataAccess.csproj DataAccess/
RUN dotnet restore API/API.csproj

COPY . .
RUN dotnet publish API/API.csproj -c Release -o /app --no-restore

# --- run --------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# Npgsql probes for Kerberos on startup and the slim image lacks the library, which logs a
# spurious "Error: libgssapi_krb5.so.2" on every boot. Password auth works regardless; this
# just keeps the log honest.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .

# The aspnet base image already binds HTTP to 8080 (ASPNETCORE_HTTP_PORTS), which is what Fly
# routes to. TLS is terminated in front of us.
EXPOSE 8080

# The database connection string is not baked in. Provide it at runtime:
#   ConnectionStrings__GameDb=Host=...;Database=...;Username=...;Password=...;SSL Mode=Require
# and the browser origin the client is served from, so CORS lets its socket through:
#   AllowedClientOrigins__0=https://your-client.fly.dev
ENTRYPOINT ["dotnet", "API.dll"]
