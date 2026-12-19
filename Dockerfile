FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /rpc
COPY .local/publish/ ./
USER app
ENTRYPOINT ["dotnet", "SimplePlanesRpc.dll"]
