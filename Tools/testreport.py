"""Prints totals and failures of a Unity test result file."""
import sys, xml.etree.ElementTree as ET
r = ET.parse(sys.argv[1]).getroot()
print({k: r.get(k) for k in ('total', 'passed', 'failed', 'skipped', 'duration')})
for c in r.iter('test-case'):
    if c.get('result') != 'Passed':
        m = c.find('.//message'); s = c.find('.//stack-trace')
        print('-', c.get('fullname'), c.get('result'), '|', (m.text or '').strip()[:400] if m is not None else '', '|', (s.text or '').strip()[:300] if s is not None else '')
