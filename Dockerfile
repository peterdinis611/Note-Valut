FROM node:24-bookworm AS frontend
WORKDIR /src/NoteValut.Web
COPY src/NoteValut.Web/package.json src/NoteValut.Web/package-lock.json ./
RUN npm ci
COPY src/NoteValut.Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NoteValut.slnx ./
COPY src/ ./src/
COPY --from=frontend /src/NoteValut.Web/wwwroot/build ./src/NoteValut.Web/wwwroot/build
COPY --from=frontend /src/NoteValut.Web/wwwroot/app.css ./src/NoteValut.Web/wwwroot/app.css
RUN dotnet publish src/NoteValut.Web/NoteValut.Web.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN mkdir -p /data
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ConnectionStrings__Default="Data Source=/data/notevalut.db"
ENV ConnectionStrings__Logs="Data Source=/data/notevalut-logs.db"
EXPOSE 8080
VOLUME ["/data"]
ENTRYPOINT ["dotnet", "NoteValut.Web.dll"]
