import importlib.util
import unittest
from pathlib import Path

path = Path(__file__).resolve().parents[1] / "scripts" / "migration-diagnostics.py"
spec = importlib.util.spec_from_file_location("migration_diagnostics", path)
diagnostics = importlib.util.module_from_spec(spec)
spec.loader.exec_module(diagnostics)


class MigrationDiagnosticsTests(unittest.TestCase):
    def test_known_error_only_prints_allowlisted_identifiers(self):
        log = 'Npgsql.PostgresException: 42P07: relation "private-data" already exists'
        self.assertEqual(diagnostics.diagnose(log), [
            "Diagnostic exception: Npgsql.PostgresException",
            "Diagnostic SQLSTATE: 42P07",
        ])

    def test_unknown_error_does_not_include_log_content(self):
        result = diagnostics.diagnose("host=private.example password=example-secret")
        self.assertEqual(result, ["Diagnostic: no allowlisted exception or SQLSTATE identified."])

    def test_build_failure_is_classified_without_details(self):
        self.assertEqual(diagnostics.diagnose("Build failed. private details"), [
            "Diagnostic: EF project build failed."
        ])


if __name__ == "__main__":
    unittest.main()
