using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;

// Windows 11 ships SQLite. Never write remote account metadata here.
sealed class Store : IDisposable
{
    const string Lib = "winsqlite3.dll";
    [DllImport(Lib, CharSet = CharSet.Unicode)]
    static extern int sqlite3_open16(string path, out IntPtr db);
    [DllImport(Lib)]
    static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib, CharSet = CharSet.Unicode)]
    static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int length, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib)]
    static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)]
    static extern int sqlite3_reset(IntPtr stmt);
    [DllImport(Lib, CharSet = CharSet.Unicode)]
    static extern int sqlite3_bind_text16(IntPtr stmt, int index, string value, int count, IntPtr copy);
    [DllImport(Lib)]
    static extern IntPtr sqlite3_column_text16(IntPtr stmt, int column);
    IntPtr db;
    static void Check(int rc)
    {
        if (rc != 0)
            throw new IOException("Library database error " + rc + ". Close other copies of SILENT and check disk space.");
    }

    public Store(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Check(sqlite3_open16(path, out db));
            int version = int.Parse(Query("PRAGMA user_version")[0]);
            if (version == 0)
            {
                Query("BEGIN IMMEDIATE");
                Query("CREATE TABLE IF NOT EXISTS library(folder TEXT, path TEXT, PRIMARY KEY(folder,path)) WITHOUT ROWID");
                Query("PRAGMA user_version=1");
                Query("COMMIT");
            }
            else if (version != 1)
                throw new IOException("Library database requires a newer version of SILENT.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    List<string> Query(string sql, string folder = null, string[] files = null)
    {
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db, sql, -1, out stmt, IntPtr.Zero));
        var output = new List<string>();
        try
        {
            if (folder != null)
                Check(sqlite3_bind_text16(stmt, 1, folder, -1, new IntPtr(-1)));
            for (int i = 0; i < (files == null ? 1 : files.Length); i++)
            {
                if (files != null)
                    Check(sqlite3_bind_text16(stmt, 2, files[i], -1, new IntPtr(-1)));
                int rc;
                while ((rc = sqlite3_step(stmt)) == 100)
                    output.Add(Marshal.PtrToStringUni(sqlite3_column_text16(stmt, 0)));
                if (rc != 101)
                    Check(rc);
                Check(sqlite3_reset(stmt));
            }

            return output;
        }
        finally
        {
            sqlite3_finalize(stmt);
        }
    }

    public string[] Read(string folder)
    {
        return Query("SELECT path FROM library WHERE folder=? ORDER BY path COLLATE NOCASE", folder).ToArray();
    }

    public void Replace(string folder, string[] files)
    {
        Query("BEGIN IMMEDIATE");
        try
        {
            Query("DELETE FROM library");
            Query("INSERT OR IGNORE INTO library VALUES(?,?)", folder, files);
            Query("COMMIT");
        }
        catch
        {
            Query("ROLLBACK");
            throw;
        }
    }

    public void Dispose()
    {
        if (db != IntPtr.Zero)
        {
            sqlite3_close(db);
            db = IntPtr.Zero;
        }
    }
}