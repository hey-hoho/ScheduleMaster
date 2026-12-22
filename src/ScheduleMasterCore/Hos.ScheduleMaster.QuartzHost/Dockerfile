
# Base image
FROM mcr.microsoft.com/dotnet/aspnet:10.0

#Working directory in the container
WORKDIR /app

#Copy the files in the current folder to the container's working directory
COPY . /app
 
#Port the Docker container exposes
EXPOSE 80 5000

#Set the default time zone
ENV TZ="Asia/Shanghai"

#Custom command-line arguments
#ENV MS_OPTS ""

#In the container, use ["dotnet","startup dll"] to run the app
ENTRYPOINT ["dotnet","Hos.ScheduleMaster.QuartzHost.dll"]

#ENTRYPOINT dotnet Hos.ScheduleMaster.QuartzHost.dll  $MS_OPTS
