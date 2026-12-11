import json
from pathlib import Path


realm = json.loads(Path("/realm.json").read_text(encoding="utf-8"))
realm["accessTokenLifespan"] = 8 * 60 * 60
client_id = "youmentor-api"
client = next(client for client in realm["clients"] if client["clientId"] == client_id)
client["directAccessGrantsEnabled"] = True
client["webOrigins"] = ["+"]

users = []
for role, count in (("mentor", 100), ("student", 1000)):
    for number in range(1, count + 1):
        username = f"{role}{number}"
        users.append({
            "username": username,
            "enabled": True,
            "firstName": role.capitalize(),
            "lastName": str(number),
            "email": f"{username}@example.test",
            "emailVerified": True,
            "credentials": [{"type": "password", "value": username, "temporary": False}],
            "clientRoles": {client_id: [role]},
        })
realm["users"] = users

destination = Path("/import/youmentor-realm.json")
temporary_file = destination.with_suffix(".tmp")
temporary_file.write_text(json.dumps(realm), encoding="utf-8")
temporary_file.replace(destination)
