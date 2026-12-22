# Builds the master and the worker from source; used by docker-compose.yml in the repository root.
#   docker build --target master -t schedulemaster-master .
#   docker build --target worker -t schedulemaster-worker .
# The Dockerfiles in Hos.ScheduleMaster.Web and Hos.ScheduleMaster.QuartzHost package an already published folder instead.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS restore
WORKDIR /src
# Restore first, so that code changes do not download the packages again
COPY Hos.ScheduleMaster.Base/Hos.ScheduleMaster.Base.csproj Hos.ScheduleMaster.Base/
COPY Hos.ScheduleMaster.Core/Hos.ScheduleMaster.Core.csproj Hos.ScheduleMaster.Core/
COPY Hos.ScheduleMaster.Web/Hos.ScheduleMaster.Web.csproj Hos.ScheduleMaster.Web/
COPY Hos.ScheduleMaster.QuartzHost/Hos.ScheduleMaster.QuartzHost.csproj Hos.ScheduleMaster.QuartzHost/
RUN dotnet restore Hos.ScheduleMaster.Web/Hos.ScheduleMaster.Web.csproj \
 && dotnet restore Hos.ScheduleMaster.QuartzHost/Hos.ScheduleMaster.QuartzHost.csproj
COPY Hos.ScheduleMaster.Base/ Hos.ScheduleMaster.Base/
COPY Hos.ScheduleMaster.Core/ Hos.ScheduleMaster.Core/
COPY Hos.ScheduleMaster.Web/ Hos.ScheduleMaster.Web/
COPY Hos.ScheduleMaster.QuartzHost/ Hos.ScheduleMaster.QuartzHost/

FROM restore AS publish-master
RUN dotnet publish Hos.ScheduleMaster.Web/Hos.ScheduleMaster.Web.csproj -c Release --no-restore -o /out

FROM restore AS publish-worker
RUN dotnet publish Hos.ScheduleMaster.QuartzHost/Hos.ScheduleMaster.QuartzHost.csproj -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS master
WORKDIR /app
ENV TZ="Asia/Shanghai"
COPY --from=publish-master /out .
# The master always listens on 30000
EXPOSE 30000
ENTRYPOINT ["dotnet", "Hos.ScheduleMaster.Web.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
ENV TZ="Asia/Shanghai"
COPY --from=publish-worker /out .
# ASP.NET Core images listen on 8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Hos.ScheduleMaster.QuartzHost.dll"]
