# The API and its EF migration bundle in one image. Built from the repository root:
#   docker build -f deploy/api.Dockerfile .
# The SDK stage runs on the build machine's own platform and cross-compiles for the target
# (linux/amd64 on Render, or linux/arm64 for an ARM server), so no emulation is needed.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

COPY RosterSensei.Domain/*.csproj RosterSensei.Domain/
COPY RosterSensei.Application/*.csproj RosterSensei.Application/
COPY RosterSensei.Infrastructure/*.csproj RosterSensei.Infrastructure/
COPY RosterSensei.Api/*.csproj RosterSensei.Api/
RUN dotnet restore RosterSensei.Api/RosterSensei.Api.csproj -a $TARGETARCH

COPY RosterSensei.Domain/ RosterSensei.Domain/
COPY RosterSensei.Application/ RosterSensei.Application/
COPY RosterSensei.Infrastructure/ RosterSensei.Infrastructure/
COPY RosterSensei.Api/ RosterSensei.Api/
RUN dotnet publish RosterSensei.Api/RosterSensei.Api.csproj -c Release -a $TARGETARCH --no-restore -o /out/app

# A single executable that applies any missing migrations, then exits. Building it starts the API's host
# to find the DbContext, and the host refuses to start without a JWT key, so it gets a throwaway one here.
RUN dotnet tool install --global dotnet-ef --version 10.0.*
ENV PATH="$PATH:/root/.dotnet/tools"
# Docker calls x86 "amd64"; .NET's runtime identifier calls it "x64".
RUN Jwt__Key=build-time-only-key-not-used-at-runtime-000000 \
    dotnet ef migrations bundle \
      --project RosterSensei.Infrastructure --startup-project RosterSensei.Api \
      --configuration Release --target-runtime "linux-$(echo "$TARGETARCH" | sed 's/^amd64$/x64/')" \
      --output /out/app/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/app .
# Crash reports are tagged with the commit they came from.
ARG SENTRY_RELEASE=""
ENV SENTRY_RELEASE=$SENTRY_RELEASE
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "RosterSensei.Api.dll"]
