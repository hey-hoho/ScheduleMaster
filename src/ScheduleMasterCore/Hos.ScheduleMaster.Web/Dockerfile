
# Base image
FROM mcr.microsoft.com/dotnet/aspnet:10.0

#Working directory in the container
WORKDIR /app

#Copy the files in the current folder to the working directory in the container
COPY . /app
 
#Port the Docker container exposes
EXPOSE 30000

#Set the default time zone
ENV TZ="Asia/Shanghai"

#Use ["dotnet","startup dll"] to run the app
ENTRYPOINT ["dotnet", "Hos.ScheduleMaster.Web.dll"]