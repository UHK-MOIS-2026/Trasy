# Conservative recognizer for Ollama's {"models":[{...}]} response.
# Exit 0 = direct model name found, 1 = absent, 2 = unrecognized/malformed.
function ws() { while (substr(body, pos, 1) ~ /^[ \t\r\n]$/ && pos <= size) pos++ }
function take(char) { ws(); if (substr(body, pos++, 1) != char) bad=1 }
function string( start, char, escaped) {
    take("\""); start=pos
    while (!bad && pos <= size) {
        char=substr(body, pos++, 1)
        if (char == "\"") return substr(body, start, pos-start-1)
        if (char ~ /[[:cntrl:]]/) bad=1
        if (char == "\\") {
            escaped=substr(body, pos++, 1)
            if (escaped == "u") {
                if (substr(body, pos, 4) !~ /^[0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F]$/) bad=1
                pos+=4
            } else if (escaped == "" || index("\"\\/bfnrt", escaped) == 0) bad=1
        }
    }
    bad=1; return ""
}
function value(depth, char, token) {
    ws(); char=substr(body, pos, 1)
    if (bad || depth > 32) { bad=1; return }
    if (char == "\"") string()
    else if (char == "{") object(depth+1, 0)
    else if (char == "[") {
        take("["); ws()
        if (substr(body, pos, 1) != "]") do {
            value(depth+1); ws(); if (substr(body, pos, 1) != ",") break; pos++
        } while (!bad)
        take("]")
    } else if (match(substr(body, pos), /^(true|false|null|-?(0|[1-9][0-9]*)([.][0-9]+)?([eE][+-]?[0-9]+)?)/)) pos+=RLENGTH
    else bad=1
}
function object(depth, model, seen, key, name) {
    take("{"); ws()
    if (substr(body, pos, 1) != "}") do {
        key=string(); take(":"); ws()
        if (model && key == "name") {
            if (seen++ || substr(body, pos, 1) != "\"") { bad=1; return }
            name=string(); if (index(name, "\\")) bad=1; if (name == expected) found=1
        } else value(depth+1)
        ws(); if (substr(body, pos, 1) != ",") break; pos++
    } while (!bad)
    take("}"); if (model && !seen) bad=1
}
{ body=body $0 "\n" }
END {
    pos=1; size=length(body); take("{"); if (string() != "models") bad=1; take(":"); take("["); ws()
    if (substr(body, pos, 1) != "]") do {
        object(1, 1); ws(); if (substr(body, pos, 1) != ",") break; pos++
    } while (!bad)
    take("]"); take("}"); ws(); if (pos != size+1) bad=1
    if (bad) exit 2; if (!found) exit 1
}
