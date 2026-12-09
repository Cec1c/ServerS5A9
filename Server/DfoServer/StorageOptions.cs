namespace DfoServer;

// 服务端主存档存储后端：Sqlite 供单测与本地单机启动，MariaDb 供高并发生产环境。
internal enum StorageProvider : byte
{
    Sqlite = 0,
    MariaDb = 1
}

internal enum MariaDbSchemaCheckMode : byte
{
    AutoInit = 0,
    Strict = 1
}
