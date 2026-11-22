-- «فواتير البيع - مستند لكل فاتورة (مثال)»: the record-page example of docs\CUSTOM-REPORTS.md (phase 2, section 0810). One row per
-- line of each sales invoice (type 14) of the open company in the period; the rows of one invoice share bill_id, which the
-- layout names as its record key, so each invoice is one page: its heading fields, its lines, its totals and its note.
CREATE OR ALTER PROCEDURE dbo.custom_rpt_example_invoices_document
    @group_id int,
    @lang varchar(5) = 'ar',
    @date_from date = NULL,
    @date_to date = NULL,
    @customer_from int = NULL,
    @customer_to int = NULL,
    @customer_ids varchar(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT bm.id AS bill_id,
           CASE WHEN @lang = 'en' THEN N'Sales invoice ' ELSE N'فاتورة بيع رقم ' END + CAST(bm.manual_id AS nvarchar(20)) AS doc_title,
           bm.manual_id AS bill_no,
           bm.bill_date,
           p.manual_id AS customer_no,
           p.name AS customer_name,
           it.name AS item_name,
           -- a sale's line is stored going out (a negative quantity): the page shows what was sold
           ABS(ISNULL(bd.quantity, 0)) AS quantity,
           ISNULL(bd.price, 0) AS price,
           ABS(ISNULL(bd.quantity, 0)) * ISNULL(bd.price, 0) AS line_total,
           ISNULL(bm.discount, 0) AS bill_discount,
           ISNULL(bm.paid, 0) AS paid,
           ISNULL(bm.remain, 0) AS remain,
           bm.note
    FROM dbo.bill_masters bm
    JOIN dbo.persons p ON p.manual_id = bm.person_id AND p.type_id = 17 AND p.group_id = bm.group_id
    JOIN dbo.bill_details bd ON bd.master_id = bm.id AND bd.visible <> 200
    LEFT JOIN dbo.items it ON it.manual_id = bd.item_id AND it.group_id = bm.group_id
    WHERE bm.group_id = @group_id
      AND bm.type_id = 14
      AND bm.visible <> 200
      AND (@date_from IS NULL OR CAST(bm.bill_date AS date) >= @date_from)
      AND (@date_to IS NULL OR CAST(bm.bill_date AS date) <= @date_to)
      AND (@customer_from IS NULL OR p.manual_id >= @customer_from)
      AND (@customer_to IS NULL OR p.manual_id <= @customer_to)
      AND (@customer_ids IS NULL OR p.manual_id IN (SELECT * FROM dbo.CSVToTable(@customer_ids)))
    ORDER BY bm.bill_date, bm.id, bd.id;
END
