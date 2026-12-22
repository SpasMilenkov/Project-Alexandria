using System.Globalization;
using System.Text;
using Builder.Configuration;

namespace Builder.Tests.Integration;

// Alexandria's Compose file with small stand-ins for its services, all built from the source folder
// like the real ones. The database is real; everything else is a script.
internal sealed class MiniTemplates : ITemplateService
{
    public const string BaseImage = "alexandria-local-postgres:latest";

    // Their image declares this folder as a volume, which Docker would create without a project label.
    private const string HideDataFolder = "\n    tmpfs: [/var/lib/postgresql]\n";

    private readonly TemplateService _real = new("Local");

    public static readonly IReadOnlyDictionary<string, string> SourceFiles = new Dictionary<string, string>
    {
        ["mini/Dockerfile"] = $"""
                               FROM {BaseImage}
                               USER root
                               COPY . /app/
                               RUN cp /app/nginx.sh /usr/local/bin/nginx && chmod +x /usr/local/bin/nginx
                               HEALTHCHECK NONE
                               """,
        ["mini/idle.sh"] = "trap 'exit 0' TERM\nwhile :; do sleep 1 & wait $!; done\n",
        ["mini/nginx.sh"] = "#!/bin/sh\nif [ \"$1\" = -t ]; then exit 0; fi\nexec sh /app/idle.sh\n",
        ["mini/capacity.sh"] = "echo 10000000000 > /output/garage-capacity.bytes\n",
        ["mini/api.sh"] = """
                          rm -f /tmp/ready
                          until psql -h postgres -XAtc 'SELECT 1'; do sleep 0.3; done
                          psql -h postgres -X -v ON_ERROR_STOP=1 -f /app/migrate.sql || exit 1
                          touch /tmp/ready
                          exec sh /app/idle.sh

                          """,
    };

    public string LoadTemplate(string templateName)
    {
        var mini = templateName switch
        {
            "docker-compose/storage.yml.template" => Storage(),
            "docker-compose/apps.yml.template" => Apps(),
            "docker-compose/media-worker.yml.template" => Idle("media-worker"),
            "docker-compose/playlist-worker.yml.template" => Idle("playlist-worker"),
            "docker-compose/lyrics-worker.yml.template" => Idle("lyrics-worker"),
            "docker-compose/document-worker.yml.template" => Idle("document-worker"),
            _ => null,
        };

        return mini ?? _real.LoadTemplate(templateName);
    }

    public string ReplaceTokens(string template, Dictionary<string, string> tokens) => _real.ReplaceTokens(template, tokens);

    private static string Storage() => new StringBuilder()
        .Append(Service("postgres",
            """
                entrypoint: ["docker-entrypoint.sh"]
                command: ["postgres"]
                stop_grace_period: 1m
                init: true
                depends_on: { pgbackrest: { condition: service_started } }
                environment:
                  POSTGRES_DB: ${DB_NAME}
                  POSTGRES_USER: ${DB_USERNAME}
                  POSTGRES_PASSWORD: ${DB_PASSWORD}
                  POSTGRES_INITDB_ARGS: --wal-segsize=1
                  PGBACKREST_IO_TIMEOUT: 5
                volumes:
                  - postgres_18_local_data:/var/lib/postgresql
                  - pgbackrest_local_client:/etc/pgbackrest:ro
                  - postgres_local_socket:/var/run/postgresql
                healthcheck: { test: ["CMD-SHELL", "pg_isready -h 127.0.0.1 -U $${POSTGRES_USER}"], interval: 1s, retries: 30 }
            """))
        .Append(Service("pgbackrest",
            """
                user: postgres
                entrypoint: ["sh", "-c", "if [ -s /etc/pgbackrest/pgbackrest.conf ]; then exec pgbackrest server; fi; exec tail -f /dev/null"]
                volumes:
                  - pgbackrest_local_server:/etc/pgbackrest:ro
                  - ${PGBACKREST_REPOSITORY:-pgbackrest_local_repository}:/var/lib/pgbackrest
                  - postgres_18_local_data:/var/lib/postgresql:ro
                  - postgres_local_socket:/var/run/postgresql
                stop_grace_period: 1s
            """))
        .Append(Service("garage",
            """
                command: ["sh", "/app/idle.sh"]
                volumes: [garage_local_meta_data:/var/lib/garage/meta, garage_local_storage_data:/var/lib/garage/data]
            """))
        .Append(Service("garage-init",
            """
                command: ["sh", "/app/capacity.sh"]
                volumes: [garage_local_meta_data:/var/lib/garage/meta, ./init-output:/output]
            """, restart: "no"))
        .Append(Service("rabbitmq",
            """
                command: ["sh", "/app/idle.sh"]
                volumes: [rabbitmq_local_data:/var/lib/rabbitmq]
            """))
        .Append(Service("rabbitmq-config",
            """
                command: ["true"]
                volumes: [rabbitmq_definitions:/definitions]
            """, restart: "no"))
        .ToString();

    // Unhealthy within seconds, as the real server is within minutes of a long migration.
    private static string Apps() => new StringBuilder()
        .Append(Service("api",
            """
                command: ["sh", "/app/api.sh"]
                environment: { PGUSER: "${DB_USERNAME}", PGDATABASE: "${DB_NAME}", PGPASSWORD: "${DB_PASSWORD}" }
                healthcheck: { test: ["CMD", "test", "-f", "/tmp/ready"], interval: 1s, retries: 2, start_period: 6s }
            """))
        .Append(Idle("frontend"))
        .Append(Service("nginx", "    command: [\"nginx\"]"))
        .ToString();

    private static string Idle(string name) => Service(name, "    command: [\"sh\", \"/app/idle.sh\"]");

    private static string Service(string name, string settings, string restart = "unless-stopped") => string.Create(CultureInfo.InvariantCulture,
        $$$"""
             {{{name}}}:
               build:
                 context: {{SOURCE_ROOT}}/mini
               restart: "{{{restart}}}"
               networks: [data-net]
           """) + "\n" + settings + (settings.Contains(":/var/lib/postgresql", StringComparison.Ordinal) ? "\n" : HideDataFolder);
}
