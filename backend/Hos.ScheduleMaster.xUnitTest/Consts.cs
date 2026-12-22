namespace Hos.ScheduleMaster.xUnitTest
{
    public static class Consts
    {
        public const string NeedsMaster = "Integration test: needs a master running on localhost:30000";

        public const string NeedsMySql = "Integration test: needs the local MySQL database in MySqlConn";

        public const string MySqlConn = "Data Source=localhost;Database=schedule_master;User ID=root;Password=1Q2w3e4r$;pooling=true;CharSet=utf8mb4;port=3306;SslMode=Disabled;TreatTinyAsBoolean=true";
    }
}
