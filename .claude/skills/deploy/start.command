#!/bin/bash
# Starts Ahnenbaum and opens it in the browser. Closing this window ends it.
# The app finds its styles and scripts only from its own folder.
cd "$(dirname "$0")/app" || exit 1
url=http://localhost:5096
(
    for _ in $(seq 60); do
        if curl -s -o /dev/null "$url"; then
            open "$url"
            break
        fi
        sleep 1
    done
) &
exec ./Ahnenbaum.Web --urls "$url"
