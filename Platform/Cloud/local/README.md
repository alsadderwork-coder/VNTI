# Files kept on this computer

Git ignores everything here except this page and the `*.example.json` files. This repository is public: never add a file from this folder to it, not even with `git add -f`.

`civil-register.json`: people the simulator puts on Jordan's civil register at every start, so that they are still there after a reset (`docker compose down -v`, or deleting `Platform/Cloud/secrets`).

1. Add the person on http://localhost:5300/registry/jor, with a photo if you have one, and check that the identity check passes.
2. On the same page, use "Save the people added by hand as a seed file" and put the file in this folder as `civil-register.json`. Or copy `civil-register.example.json` and type the values; `photoBase64` (JPEG or PNG) is optional.
3. The simulator reads it when it starts. The register page says how many people it added, or what is wrong.

A passport number that is already on the register is left as it is. To change a person, remove them on the page, correct the file and restart the simulator (`docker compose -f Platform/Cloud/docker-compose.yml restart simulators`).
