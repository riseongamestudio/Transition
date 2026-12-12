import json
import shutil
import tempfile
import unittest
from pathlib import Path
from export_sandbox import export, git, seal, shipping_files, verify
from sandbox_host import sealed_sources


class ExportTests(unittest.TestCase):
    def test_ignored_files_are_not_exported_and_shipped_files_are(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory) / 'source'; root.mkdir()
            git(root, 'init', '-q')
            (root / 'package.json').write_text('{"name":"com.example.probe"}')
            (root / '.gitignore').write_text('ignored.cs\n')
            (root / '.gitattributes').write_text('development export-ignore\n')
            (root / 'development').mkdir()
            (root / 'development/tool.cs').write_text('class Tool{}')
            (root / 'ignored.cs').write_text('class Ignored{}')
            (root / 'shipped.cs').write_text('class Shipped{}')
            inventory = shipping_files(root)
            self.assertIn('shipped.cs', inventory)
            self.assertNotIn('ignored.cs', inventory)
            self.assertNotIn('development/tool.cs', inventory)
            data = seal([root])
            destination = Path(export(data, Path(directory) / 'exports')['com.example.probe'])
            (destination / 'ignored.cs').write_text('class Contamination{}')
            with self.assertRaises(ValueError): verify(destination, data['packages']['com.example.probe']['files'])
            (root / 'extra.cs').write_text('class AddedAfterSeal{}')
            with self.assertRaises(ValueError): export(data, Path(directory) / 'later')

    def test_explicit_roots_are_exported_or_rejected_against_the_seal(self):
        with tempfile.TemporaryDirectory() as directory:
            base = Path(directory)
            transitions = base / 'transitions'; serializables = base / 'serializables'
            for root, name in ((transitions, 'com.riseon.transitions'), (serializables, 'com.riseon.serializables')):
                root.mkdir(); git(root, 'init', '-q')
                (root / 'package.json').write_text(json.dumps({'name': name}))
                (root / 'README.md').write_text('sealed')
            expected = seal([transitions, serializables])
            seal_path = base / 'seal.json'; seal_path.write_text(json.dumps(expected))
            alternate = base / 'serializables-alternate'
            shutil.copytree(serializables, alternate)
            resolved = sealed_sources(seal_path, transitions, alternate)
            self.assertEqual(resolved['packages']["com.riseon.serializables"]['root'], str(alternate.resolve()))
            (alternate / 'README.md').write_text('different root bytes')
            with self.assertRaises(ValueError): sealed_sources(seal_path, transitions, alternate)


if __name__ == '__main__':
    unittest.main()
