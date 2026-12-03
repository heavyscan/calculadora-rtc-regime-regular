using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace CalculadoraRTC
{
    internal static class NativeSqlite
    {
        private const string DllName = "winsqlite3.dll";

        public const int SQLITE_OK = 0;
        public const int SQLITE_ROW = 100;
        public const int SQLITE_DONE = 101;

        public const int SQLITE_OPEN_READONLY = 0x00000001;
        public const int SQLITE_OPEN_READWRITE = 0x00000002;
        public const int SQLITE_OPEN_CREATE = 0x00000004;
        public const int SQLITE_OPEN_FULLMUTEX = 0x00010000;

        public const int SQLITE_INTEGER = 1;
        public const int SQLITE_FLOAT = 2;
        public const int SQLITE_TEXT = 3;
        public const int SQLITE_BLOB = 4;
        public const int SQLITE_NULL = 5;

        public static readonly IntPtr SQLITE_TRANSIENT = new IntPtr(-1);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_open_v2(byte[] filenameUtf8, out IntPtr db, int flags, IntPtr zVfs);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_close_v2(IntPtr db);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_exec(IntPtr db, byte[] sqlUtf8, IntPtr callback, IntPtr arg, out IntPtr errMsg);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void sqlite3_free(IntPtr ptr);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sqlUtf8, int nByte, out IntPtr stmt, out IntPtr pzTail);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_step(IntPtr stmt);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_reset(IntPtr stmt);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_clear_bindings(IntPtr stmt);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] valUtf8, int nByte, IntPtr destructor);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_bind_double(IntPtr stmt, int index, double val);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_bind_int64(IntPtr stmt, int index, long val);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_bind_null(IntPtr stmt, int index);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_bind_parameter_index(IntPtr stmt, byte[] nameUtf8);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_column_count(IntPtr stmt);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr sqlite3_column_name(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_column_type(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_column_bytes(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern double sqlite3_column_double(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_changes(IntPtr db);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr sqlite3_errmsg(IntPtr db);

        public static byte[] ToUtf8NullTerminated(string text)
        {
            if (text == null) return new byte[] { 0 };
            int byteCount = Encoding.UTF8.GetByteCount(text);
            byte[] buf = new byte[byteCount + 1];
            Encoding.UTF8.GetBytes(text, 0, text.Length, buf, 0);
            buf[byteCount] = 0;
            return buf;
        }

        public static string FromUtf8Ptr(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return string.Empty;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return string.Empty;
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        public static string FromUtf8PtrWithLen(IntPtr ptr, int byteLen)
        {
            if (ptr == IntPtr.Zero || byteLen <= 0) return string.Empty;
            byte[] buf = new byte[byteLen];
            Marshal.Copy(ptr, buf, 0, byteLen);
            return Encoding.UTF8.GetString(buf);
        }
    }

    public sealed class SqliteDb : IDisposable
    {
        private IntPtr _db;

        public string Caminho { get; private set; }

        public SqliteDb(string caminho, bool somenteLeitura)
        {
            Caminho = caminho;
            int flags = somenteLeitura
                ? (NativeSqlite.SQLITE_OPEN_READONLY | NativeSqlite.SQLITE_OPEN_FULLMUTEX)
                : (NativeSqlite.SQLITE_OPEN_READWRITE | NativeSqlite.SQLITE_OPEN_CREATE | NativeSqlite.SQLITE_OPEN_FULLMUTEX);

            IntPtr handle;
            int rc = NativeSqlite.sqlite3_open_v2(NativeSqlite.ToUtf8NullTerminated(caminho), out handle, flags, IntPtr.Zero);
            if (rc != NativeSqlite.SQLITE_OK)
            {
                string msg = handle != IntPtr.Zero ? NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_errmsg(handle)) : rc.ToString();
                if (handle != IntPtr.Zero) NativeSqlite.sqlite3_close_v2(handle);
                throw new InvalidOperationException(string.Format("Erro ao abrir SQLite '{0}': {1}", caminho, msg));
            }
            _db = handle;
        }

        public void ExecuteNonQuery(string sql)
        {
            IntPtr errPtr;
            int rc = NativeSqlite.sqlite3_exec(_db, NativeSqlite.ToUtf8NullTerminated(sql), IntPtr.Zero, IntPtr.Zero, out errPtr);
            if (rc != NativeSqlite.SQLITE_OK)
            {
                string err = NativeSqlite.FromUtf8Ptr(errPtr);
                if (errPtr != IntPtr.Zero) NativeSqlite.sqlite3_free(errPtr);
                throw new InvalidOperationException(string.Format("Erro SQLite exec: {0}", err));
            }
        }

        public int ExecuteParameterized(string sql, params object[] positionalArgs)
        {
            IntPtr stmt;
            IntPtr tail;
            byte[] sqlBytes = NativeSqlite.ToUtf8NullTerminated(sql);
            int rc = NativeSqlite.sqlite3_prepare_v2(_db, sqlBytes, sqlBytes.Length - 1, out stmt, out tail);
            if (rc != NativeSqlite.SQLITE_OK)
            {
                throw new InvalidOperationException("Erro prepare SQLite: " + NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_errmsg(_db)));
            }
            try
            {
                if (positionalArgs != null)
                {
                    for (int i = 0; i < positionalArgs.Length; i++)
                    {
                        BindValue(stmt, i + 1, positionalArgs[i]);
                    }
                }
                int stepRc = NativeSqlite.sqlite3_step(stmt);
                if (stepRc != NativeSqlite.SQLITE_DONE && stepRc != NativeSqlite.SQLITE_ROW)
                {
                    throw new InvalidOperationException("Erro step SQLite: " + NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_errmsg(_db)));
                }
                return NativeSqlite.sqlite3_changes(_db);
            }
            finally
            {
                NativeSqlite.sqlite3_finalize(stmt);
            }
        }

        public List<Dictionary<string, object>> Query(string sql, Dictionary<string, object> namedParams, params object[] positionalArgs)
        {
            IntPtr stmt;
            IntPtr tail;
            byte[] sqlBytes = NativeSqlite.ToUtf8NullTerminated(sql);
            int rc = NativeSqlite.sqlite3_prepare_v2(_db, sqlBytes, sqlBytes.Length - 1, out stmt, out tail);
            if (rc != NativeSqlite.SQLITE_OK)
            {
                throw new InvalidOperationException("Erro prepare Query SQLite: " + NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_errmsg(_db)) + " | SQL: " + sql);
            }
            try
            {
                if (namedParams != null)
                {
                    foreach (KeyValuePair<string, object> kv in namedParams)
                    {
                        string keyName = kv.Key.StartsWith(":") ? kv.Key : (":" + kv.Key);
                        int idx = NativeSqlite.sqlite3_bind_parameter_index(stmt, NativeSqlite.ToUtf8NullTerminated(keyName));
                        if (idx > 0)
                        {
                            BindValue(stmt, idx, kv.Value);
                        }
                    }
                }
                if (positionalArgs != null && positionalArgs.Length > 0)
                {
                    for (int i = 0; i < positionalArgs.Length; i++)
                    {
                        BindValue(stmt, i + 1, positionalArgs[i]);
                    }
                }

                List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                int colCount = NativeSqlite.sqlite3_column_count(stmt);
                string[] colNames = new string[colCount];
                for (int c = 0; c < colCount; c++)
                {
                    colNames[c] = NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_column_name(stmt, c));
                }

                while (true)
                {
                    int s = NativeSqlite.sqlite3_step(stmt);
                    if (s == NativeSqlite.SQLITE_ROW)
                    {
                        Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        for (int c = 0; c < colCount; c++)
                        {
                            int tp = NativeSqlite.sqlite3_column_type(stmt, c);
                            object val = null;
                            if (tp == NativeSqlite.SQLITE_INTEGER)
                                val = NativeSqlite.sqlite3_column_int64(stmt, c);
                            else if (tp == NativeSqlite.SQLITE_FLOAT)
                                val = NativeSqlite.sqlite3_column_double(stmt, c);
                            else if (tp == NativeSqlite.SQLITE_TEXT)
                            {
                                IntPtr pTxt = NativeSqlite.sqlite3_column_text(stmt, c);
                                int nBytes = NativeSqlite.sqlite3_column_bytes(stmt, c);
                                val = NativeSqlite.FromUtf8PtrWithLen(pTxt, nBytes);
                            }
                            row[colNames[c]] = val;
                        }
                        list.Add(row);
                    }
                    else if (s == NativeSqlite.SQLITE_DONE)
                    {
                        break;
                    }
                    else
                    {
                        throw new InvalidOperationException("Erro leitura linha SQLite: " + NativeSqlite.FromUtf8Ptr(NativeSqlite.sqlite3_errmsg(_db)));
                    }
                }
                return list;
            }
            finally
            {
                NativeSqlite.sqlite3_finalize(stmt);
            }
        }

        public Dictionary<string, object> QueryFirstOrDefault(string sql, Dictionary<string, object> namedParams, params object[] positionalArgs)
        {
            List<Dictionary<string, object>> rows = Query(sql, namedParams, positionalArgs);
            return rows.Count > 0 ? rows[0] : null;
        }

        public static void BindValue(IntPtr stmt, int index, object val)
        {
            if (val == null || val is DBNull)
            {
                NativeSqlite.sqlite3_bind_null(stmt, index);
            }
            else if (val is int)
            {
                NativeSqlite.sqlite3_bind_int64(stmt, index, (int)val);
            }
            else if (val is long)
            {
                NativeSqlite.sqlite3_bind_int64(stmt, index, (long)val);
            }
            else if (val is bool)
            {
                NativeSqlite.sqlite3_bind_int64(stmt, index, ((bool)val) ? 1L : 0L);
            }
            else if (val is decimal)
            {
                NativeSqlite.sqlite3_bind_double(stmt, index, (double)(decimal)val);
            }
            else if (val is double)
            {
                NativeSqlite.sqlite3_bind_double(stmt, index, (double)val);
            }
            else if (val is float)
            {
                NativeSqlite.sqlite3_bind_double(stmt, index, (double)(float)val);
            }
            else
            {
                string s = Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture);
                byte[] utf8 = Encoding.UTF8.GetBytes(s);
                NativeSqlite.sqlite3_bind_text(stmt, index, utf8, utf8.Length, NativeSqlite.SQLITE_TRANSIENT);
            }
        }

        public IntPtr RawHandle { get { return _db; } }

        public void Dispose()
        {
            if (_db != IntPtr.Zero)
            {
                NativeSqlite.sqlite3_close_v2(_db);
                _db = IntPtr.Zero;
            }
        }
    }
}
