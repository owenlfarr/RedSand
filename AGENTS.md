
# Red Sand
Start with the relevant part of PROJECT_CONTEXT.md and the matching code in Assets/Scripts. Multiplayer ownership and level transfer live under Assets/Scripts/Networking. Editor checks live under Assets/Scripts/Editor and runtime test fixtures under Assets/Scripts/Testing.
Search Assets, Packages and ProjectSettings first. Skip Library, Temp, Logs, obj, builds and MultiplayerTest by default. Open the specific log or fixture when diagnosing a test.
For three-player changes verify one host and two clients, player ownership, reconnect or late arrival where supported, and the relevant night transition. Preserve Unity .meta GUIDs and serialized scene references. Profile AI and rendering on a representative night. Keep source art in ArtSource and runtime resources in Assets/Resources.
