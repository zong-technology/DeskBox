/* Optional independent interoperability check with open62541 1.4.
 * Synthetic changing DataSource on localhost, no write callback. */
#include <open62541/server.h>
#include <open62541/server_config_default.h>
#include <stdio.h>
#include <stdlib.h>

static unsigned samples, added, removed;

static UA_StatusCode sample(UA_Server *server, const UA_NodeId *session, void *context,
                            const UA_NodeId *node, void *data, UA_Boolean timestamp,
                            const UA_NumericRange *range, UA_DataValue *value) {
    UA_Double pressure = 10.25 + samples++;
    UA_StatusCode code = UA_Variant_setScalarCopy(&value->value, &pressure, &UA_TYPES[UA_TYPES_DOUBLE]);
    if(code != UA_STATUSCODE_GOOD)
        return code;
    value->hasValue = value->hasStatus = true;
    value->status = samples % 3 == 0 ? UA_STATUSCODE_UNCERTAINLASTUSABLEVALUE :
                    samples % 3 == 1 ? UA_STATUSCODE_GOOD : UA_STATUSCODE_BADNOCOMMUNICATION;
    value->hasSourceTimestamp = timestamp;
    value->sourceTimestamp = UA_DateTime_now();
    printf("SOURCE sample=%u synthetic=%.2f quality=0x%08X\n", samples, pressure, value->status);
    return UA_STATUSCODE_GOOD;
}

static void monitor(UA_Server *server, const UA_NodeId *session, void *context,
                    const UA_NodeId *node, void *data, UA_UInt32 attribute, UA_Boolean deleted) {
    if(deleted) removed++;
    else added++;
    printf("MONITOR attribute=%u added=%u removed=%u\n", attribute, added, removed);
}

int main(int argc, char **argv) {
    setvbuf(stdout, NULL, _IONBF, 0);
    int port = argc == 2 ? atoi(argv[1]) : 0;
    if(port < 1024 || port > 65535) return 2;
    UA_ServerConfig config = {0};
    if(UA_ServerConfig_setMinimal(&config, (UA_UInt16)port, NULL) != UA_STATUSCODE_GOOD ||
       config.serverUrlsSize != 1) return 3;
    char url[64];
    snprintf(url, sizeof(url), "opc.tcp://127.0.0.1:%d/", port);
    UA_String_clear(&config.serverUrls[0]);
    config.serverUrls[0] = UA_STRING_ALLOC(url);
    config.monitoredItemRegisterCallback = monitor;
    UA_Server *server = UA_Server_newWithConfig(&config);
    if(!server) return 4;
    UA_UInt16 ns = UA_Server_addNamespace(server, "urn:deskbox:open62541");
    UA_VariableAttributes attr = UA_VariableAttributes_default;
    attr.accessLevel = UA_ACCESSLEVELMASK_READ;
    attr.displayName = UA_LOCALIZEDTEXT("en", "Pressure");
    attr.dataType = UA_TYPES[UA_TYPES_DOUBLE].typeId;
    UA_DataSource source = {sample, NULL};
    UA_StatusCode result = UA_Server_addDataSourceVariableNode(
        server, UA_NODEID_STRING(ns, "Pressure"), UA_NODEID_NUMERIC(0, UA_NS0ID_OBJECTSFOLDER),
        UA_NODEID_NUMERIC(0, UA_NS0ID_ORGANIZES), UA_QUALIFIEDNAME(ns, "Pressure"),
        UA_NODEID_NUMERIC(0, UA_NS0ID_BASEDATAVARIABLETYPE), attr, source, NULL, NULL);
    if(result != UA_STATUSCODE_GOOD || UA_Server_run_startup(server) != UA_STATUSCODE_GOOD) return 5;
    printf("READY %s ns=%u\n", url, ns);
    UA_DateTime until = UA_DateTime_nowMonotonic() + 20 * UA_DATETIME_SEC;
    UA_ServerStatistics stats;
    do {
        UA_Server_run_iterate(server, true);
        stats = UA_Server_getStatistics(server);
        if(removed == 2 && !stats.ss.currentSessionCount && !stats.scs.currentChannelCount) break;
    } while(UA_DateTime_nowMonotonic() < until);
    printf("FINAL added=%u removed=%u sessions=%zu channels=%zu totalSessions=%zu\n",
           added, removed, stats.ss.currentSessionCount, stats.scs.currentChannelCount, stats.ss.cumulatedSessionCount);
    UA_Server_run_shutdown(server);
    UA_Server_delete(server);
    return (added == 2 && removed == 2 && stats.ss.cumulatedSessionCount == 2 &&
            !stats.ss.currentSessionCount && !stats.scs.currentChannelCount) ? 0 : 6;
}
