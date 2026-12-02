using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.SqlClient;

namespace Bussiness
{
    /// <summary>
    /// Database changes made by the admin site's "Cấu hình" page (GameAdmin.Web). Plain SQL rather than stored
    /// procedures, so the page works on databases created before it existed (the scripts in Database/mariadb only
    /// run when a database is created). Same connection as ServiceBussiness and PlayerBussiness ("conString",
    /// Project_Player34): Rate and Server_Config also exist in Project_Game34, but the game servers read these.
    /// </summary>
    public class AdminBussiness : BaseBussiness
    {
        /// <summary>Rate.Type: what a rate multiplies (Game.Server eRateType).</summary>
        public const int ExperienceRate = 0, RichesRate = 1, OfferRate = 2;

        // RateMgr.IsValid compares the year, then the day of the year, then the time of day, each on its own:
        // a rate valid every day of every year runs from 1 January to 31 December of a leap year (day 366), all day.
        private const string AlwaysBeginDay = "2000-01-01 00:00:00", AlwaysEndDay = "2096-12-31 00:00:00";
        private const string AlwaysBeginTime = "2000-01-01 00:00:00", AlwaysEndTime = "2000-01-01 23:59:59.999";

        /// <summary>The rate of each type on the first game server (1 when it has none), as RateMgr picks it: the first row of the type.</summary>
        public Dictionary<int, double> GetRates()
        {
            Dictionary<int, double> rates = new Dictionary<int, double> { [ExperienceRate] = 1, [RichesRate] = 1, [OfferRate] = 1 };
            DataTable table = db.GetDataTableBySqlcomm("Rate",
                "SELECT `Type`, `Rate` FROM `Rate` WHERE `ServerID` = (SELECT MIN(`ID`) FROM `Server_List`) ORDER BY `Type`");
            HashSet<int> seen = new HashSet<int>();
            foreach (DataRow row in table.Rows)
            {
                int type = Convert.ToInt32(row["Type"]);
                if (rates.ContainsKey(type) && seen.Add(type))
                {
                    double rate = Convert.ToDouble(row["Rate"]);
                    rates[type] = rate == 0 ? 1 : rate;
                }
            }
            return rates;
        }

        /// <summary>
        /// Replaces the rates of a type on every game server (Server_List) with one valid all the time; a rate of 1
        /// only removes them. This also removes timed rates of that type (events).
        /// </summary>
        public bool SetRate(int type, double rate)
        {
            SqlParameter[] remove = { new SqlParameter("@Type", type) };
            if (!db.Exesqlcomm("DELETE FROM `Rate` WHERE `Type` = @Type AND `ServerID` IN (SELECT `ID` FROM `Server_List`)", remove))
            {
                return false;
            }
            if (Math.Abs(rate - 1) < 0.001)
            {
                return true;
            }
            SqlParameter[] add =
            {
                new SqlParameter("@Type", type),
                new SqlParameter("@Rate", Math.Round(rate, 2)),
                new SqlParameter("@BeginDay", AlwaysBeginDay),
                new SqlParameter("@EndDay", AlwaysEndDay),
                new SqlParameter("@BeginTime", AlwaysBeginTime),
                new SqlParameter("@EndTime", AlwaysEndTime),
            };
            return db.Exesqlcomm("INSERT INTO `Rate` (`ServerID`, `Rate`, `BeginDay`, `EndDay`, `BeginTime`, `EndTime`, `Type`) "
                + "SELECT `ID`, @Rate, @BeginDay, @EndDay, @BeginTime, @EndTime, @Type FROM `Server_List`", add);
        }

        /// <summary>Sys_Users_Detail.State of a character: 1 while the game server has it online.</summary>
        public int GetState(int userId)
        {
            return db.GetRecordCount("SELECT `State` FROM `Sys_Users_Detail` WHERE `UserID` = " + userId);
        }

        /// <summary>Sets a character's VIP (Sys_VIP_Info); only while the character is offline, or the game server saves over it.</summary>
        public bool SetVip(int userId, int typeVip, int level, int exp, DateTime expireDay)
        {
            SqlParameter[] p =
            {
                new SqlParameter("@UserID", userId),
                new SqlParameter("@Type", typeVip),
                new SqlParameter("@Level", level),
                new SqlParameter("@Exp", exp),
                new SqlParameter("@Expire", expireDay),
            };
            return db.Exesqlcomm("INSERT INTO `Sys_VIP_Info` (`UserID`, `typeVIP`, `VIPLevel`, `VIPExp`, `VIPExpireDay`, `VIPLastdate`) "
                + "VALUES (@UserID, @Type, @Level, @Exp, @Expire, NOW(3)) "
                + "ON DUPLICATE KEY UPDATE `typeVIP` = @Type, `VIPLevel` = @Level, `VIPExp` = @Exp, `VIPExpireDay` = @Expire", p);
        }
    }
}
