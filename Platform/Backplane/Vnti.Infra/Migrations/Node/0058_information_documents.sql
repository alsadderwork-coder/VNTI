-- Ahmad 23 December 2026: the documents an officer asks for in "Request information" come from the lookup library
-- (Workflow > Lookups, code information-documents), so each country adds, renames and retires them itself. Added here
-- rather than by a seed file so that a node that is already running gets the list too; a country that has a lookup with
-- this code keeps its own.
WITH added AS (
    INSERT INTO country_lookup (id, version, country_code, code, name_json, created_by, created_at, updated_by, updated_at)
    VALUES (gen_random_uuid(), 1, '{{country_code}}', 'information-documents', '{"en":"Documents an officer can ask for","ar":"المستندات التي يمكن للموظف طلبها"}', 'system', now(), 'system', now())
    ON CONFLICT (code) DO NOTHING
    RETURNING id
)
INSERT INTO country_lookup_item (id, version, lookup_id, code, label_json, sort_index, active_from, active_to, updated_by, updated_at)
SELECT gen_random_uuid(), 1, added.id, item.code, item.label, item.sort_index, now(), NULL, 'system', now()
FROM added CROSS JOIN (VALUES
    ('passport-copy', '{"en":"Passport copy (photo page)","ar":"نسخة جواز السفر (صفحة الصورة)"}', 1),
    ('previous-passport', '{"en":"Previous passport","ar":"جواز السفر السابق"}', 2),
    ('national-id', '{"en":"National identity card","ar":"بطاقة الهوية الوطنية"}', 3),
    ('residence-permit', '{"en":"Residence permit","ar":"تصريح الإقامة"}', 4),
    ('bank-statement', '{"en":"Bank statement","ar":"كشف حساب بنكي"}', 5),
    ('employment-letter', '{"en":"Employment letter","ar":"شهادة عمل"}', 6),
    ('invitation-letter', '{"en":"Invitation letter","ar":"خطاب دعوة"}', 7),
    ('accommodation-booking', '{"en":"Accommodation booking","ar":"حجز السكن"}', 8),
    ('return-ticket', '{"en":"Return or onward ticket","ar":"تذكرة العودة أو المتابعة"}', 9),
    ('travel-insurance', '{"en":"Travel insurance","ar":"تأمين السفر"}', 10),
    ('police-clearance', '{"en":"Police clearance certificate","ar":"شهادة عدم محكومية"}', 11),
    ('name-change', '{"en":"Marriage or name change certificate","ar":"شهادة زواج أو تغيير اسم"}', 12)
) AS item (code, label, sort_index);
