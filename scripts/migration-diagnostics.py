#!/usr/bin/env python3
"""Print allowlisted error identifiers, never the potentially sensitive EF log."""

import re
import sys
from pathlib import Path

SQLSTATES = {
    "0A000", "23505", "25006", "28000", "28P01", "28P02", "3D000", "3F000",
    "40001", "42501", "42601", "42701", "42703", "42704", "42710", "42883",
    "42P01", "42P06", "42P07", "55006", "55P03", "57P03", "XX000",
}
EXCEPTIONS = (
    "Npgsql.PostgresException", "Npgsql.NpgsqlException", "System.ArgumentException",
    "System.InvalidOperationException", "System.TimeoutException",
    "System.Net.Sockets.SocketException", "System.Security.Authentication.AuthenticationException",
    "System.IO.IOException", "Microsoft.EntityFrameworkCore.DbUpdateException",
)


def diagnose(log: str) -> list[str]:
    lines = []
    for name in EXCEPTIONS:
        if name in log:
            lines.append(f"Diagnostic exception: {name}")
    for code in sorted(SQLSTATES):
        if re.search(rf"(?<![A-Za-z0-9]){code}(?![A-Za-z0-9])", log):
            lines.append(f"Diagnostic SQLSTATE: {code}")
    if "Build failed." in log:
        lines.append("Diagnostic: EF project build failed.")
    return lines or ["Diagnostic: no allowlisted exception or SQLSTATE identified."]


if __name__ == "__main__":
    for line in diagnose(Path(sys.argv[1]).read_text(encoding="utf-8", errors="replace")):
        print(line)
