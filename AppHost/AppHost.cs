using Microsoft.Extensions.Hosting;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
var builder = DistributedApplication.CreateBuilder(args);

var sql = builder.AddSqlServer("sql")
    .WithImageTag("2025-CU9-GDR1-ubuntu-24.04")
    .WithDataVolume("sql-data")
    .WithLifetime(ContainerLifetime.Persistent);
var identityDatabase = sql.AddDatabase("identity");
var managementDatabase = sql.AddDatabase("management-database", "management");
var redirectionDatabase = sql.AddDatabase("redirection-database", "redirection");

var redis = builder.AddRedis("redis")
    .WithDataVolume("redis-data")
    .WithLifetime(ContainerLifetime.Persistent);
var kafka = builder.AddKafka("kafka")
    .WithLifetime(ContainerLifetime.Persistent)
    .OnResourceReady(async (resource, _, cancellationToken) =>
    {
        var connectionString = await resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
        using var adminClient = new AdminClientBuilder(new AdminClientConfig
        {
            BootstrapServers = connectionString
        }).Build();
        try
        {
            await adminClient.CreateTopicsAsync(
            [
                new()
            {
                Name = "urls-visited",
                NumPartitions = 8,
                ReplicationFactor = 1
            },
            new()
            {
                Name = "urls-created",
                NumPartitions = 8,
                ReplicationFactor = 1
            },
            new()
            {
                Name = "urls-deleted",
                NumPartitions = 8,
                ReplicationFactor = 1
            }
            ]);
        }
        catch (CreateTopicsException ex) when (ex.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            // Topic already exists (e.g., when using a persistent volume)
        }
    });
kafka.WithEnvironment(context =>
{
    // Override the default localhost listener with 127.0.0.1
    // Note: Aspire's confluent-local image uses PLAINTEXT for internal (29092) and PLAINTEXT_HOST for external
    var port = kafka.Resource.PrimaryEndpoint.Port;
    context.EnvironmentVariables["KAFKA_ADVERTISED_LISTENERS"] =
        $"PLAINTEXT://127.0.0.1:29092,PLAINTEXT_HOST://127.0.0.1:{port}";
});
var kubernetes = builder.AddKubernetesEnvironment("k8s");
var sqlStorage = kubernetes.AddPersistentVolume("sql-data")
    .WithCapacity(builder.AddParameter("sql-storage-capacity", "20Gi"));
var redisStorage = kubernetes.AddPersistentVolume("redis-data")
    .WithCapacity(builder.AddParameter("redis-storage-capacity", "8Gi"));
sql.WithPersistentVolume(sqlStorage);
redis.WithPersistentVolume(redisStorage);
var publicHostname = builder.AddParameter("public-hostname", "urlshortener.example.com");
var publicTlsSecret = builder.AddParameter("public-tls-secret", "urlshortener-tls");
var shortUrlBaseAddress = builder.AddParameter("short-url-base-address",
    builder.Environment.IsDevelopment() ? "http://localhost:5000" : "https://urlshortener.example.com");
var emailSmtpHost = builder.AddParameter("email-smtp-host",
    builder.Environment.IsDevelopment() ? "localhost" : "smtp.example.com");
var emailSmtpPort = builder.AddParameter("email-smtp-port",
    builder.Environment.IsDevelopment() ? "1025" : "587");
var emailSmtpUsername = builder.AddParameter("email-smtp-username", "user@example.com", secret: true);
var emailSmtpPassword = builder.AddParameter("email-smtp-password", "password", secret: true);
var emailSmtpEnableSsl = builder.AddParameter("email-smtp-enable-ssl",
    builder.Environment.IsDevelopment() ? "false" : "true");
if (builder.Environment.IsDevelopment())
{
    builder.AddContainer("mailcatcher", "sj26/mailcatcher:v0.11.0")
        .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp")
        .WithHttpEndpoint(port: 1080, targetPort: 1080, name: "web");
}

var management = builder.AddDotnetProject("management", "../Management/Management.csproj")
    .WithReference(managementDatabase, "management")
    .WithReference(kafka)
    .WithEnvironment("ConnectionStrings__kafka", () => $"127.0.0.1:{kafka.Resource.PrimaryEndpoint.Port}")
    .WithEnvironment("KAFKA_HOST", "127.0.0.1")
    .WithEnvironment("ShortUrl__BaseAddress", shortUrlBaseAddress)
    .WaitFor(managementDatabase)
    .WaitFor(kafka)
    .WithHttpEndpoint(port: 5001, targetPort: 8001, name: "http")
    .WithHttpsEndpoint(port: 5501, targetPort: 8501, name: "https")
    .WithHttpHealthCheck("/health");

var redirection = builder.AddDotnetProject("redirection", "../Redirection/Redirection.csproj")
    .WithReference(redirectionDatabase, "redirection")
    .WithReference(redis)
    .WithReference(kafka)
    .WithEnvironment("ConnectionStrings__kafka", () => $"127.0.0.1:{kafka.Resource.PrimaryEndpoint.Port}")
    .WithEnvironment("KAFKA_HOST", "127.0.0.1")
    .WaitFor(redirectionDatabase)
    .WaitFor(redis)
    .WaitFor(kafka)
    .WithHttpEndpoint(port: 5002, targetPort: 8002, name: "http")
    .WithHttpsEndpoint(port: 5502, targetPort: 8502, name: "https")
    .WithHttpHealthCheck("/health");

var web = builder.AddDotnetProject("web", "../URLShortener.Web/URLShortener.Web/URLShortener.Web.csproj")
    .WithReference(identityDatabase)
    .WithReference(redis)
    .WithEnvironment("Email__Smtp__Host", emailSmtpHost)
    .WithEnvironment("Email__Smtp__Port", emailSmtpPort)
    .WithEnvironment("Email__Smtp__Username", emailSmtpUsername)
    .WithEnvironment("Email__Smtp__Password", emailSmtpPassword)
    .WithEnvironment("Email__Smtp__EnableSsl", emailSmtpEnableSsl)
    .WaitFor(identityDatabase)
    .WaitFor(redis)
    .WithHttpEndpoint(port: 5003, targetPort: 8003, name: "http")
    .WithHttpsEndpoint(port: 5503, targetPort: 8503, name: "https")
    .WithHttpHealthCheck("/health");

var gateway = builder.AddDotnetProject("gateway", "../Gateway/Gateway.csproj")
    .WithReference(redis)
    .WithReference(management)
    .WithReference(redirection)
    .WithReference(web)
    .WithEnvironment("ReverseProxy__Clusters__management__Destinations__management__Address", management.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__redirection__Destinations__redirection__Address", redirection.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__web__Destinations__web__Address", web.GetEndpoint("http"))
    .WaitFor(redis)
    .WaitFor(management)
    .WaitFor(redirection)
    .WaitFor(web)
    .WithHttpEndpoint(port: 5000, targetPort: 8000, name: "http")
    .WithHttpsEndpoint(port: 5443, targetPort: 8443, name: "https")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health");

web.WithEnvironment("Gateway__BaseAddress", gateway.GetEndpoint("http"));

sql.PublishAsKubernetesService(_ => { });
redis.PublishAsKubernetesService(_ => { });
kafka.PublishAsKubernetesService(_ => { });
management.PublishAsKubernetesService(_ => { });
redirection.PublishAsKubernetesService(_ => { });
web.PublishAsKubernetesService(_ => { });
gateway.PublishAsKubernetesService(_ => { });

kubernetes.AddIngress("public")
    .WithIngressClass("nginx")
    .WithHostname(publicHostname)
    .WithTls(publicTlsSecret)
    .WithPath("/", gateway.GetEndpoint("http"));

builder.Build().Run();
