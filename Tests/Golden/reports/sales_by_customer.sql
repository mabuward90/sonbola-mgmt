-- «مبيعات كل زبون (مثال)»: the example custom report of docs\CUSTOM-REPORTS.md. Sales invoices (type 14) of the open company,
-- per customer, in the period; the customers' range is their numbers (persons.manual_id), as in the built-in reports.
CREATE OR ALTER PROCEDURE dbo.custom_rpt_example_sales_by_customer
    @group_id int,
    @date_from date = NULL,
    @date_to date = NULL,
    @customer_from int = NULL,
    @customer_to int = NULL,
    @customer_ids varchar(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.manual_id AS customer_no,
           p.name AS customer_name,
           COUNT(*) AS invoices,
           SUM(ISNULL(bm.total, 0) - ISNULL(bm.discount, 0)) AS total,
           SUM(ISNULL(bm.paid, 0)) AS paid,
           SUM(ISNULL(bm.remain, 0)) AS remain
    FROM dbo.bill_masters bm
    JOIN dbo.persons p ON p.manual_id = bm.person_id AND p.type_id = 17 AND p.group_id = bm.group_id
    WHERE bm.group_id = @group_id
      AND bm.type_id = 14
      AND bm.visible <> 200
      AND (@date_from IS NULL OR CAST(bm.bill_date AS date) >= @date_from)
      AND (@date_to IS NULL OR CAST(bm.bill_date AS date) <= @date_to)
      AND (@customer_from IS NULL OR p.manual_id >= @customer_from)
      AND (@customer_to IS NULL OR p.manual_id <= @customer_to)
      AND (@customer_ids IS NULL OR p.manual_id IN (SELECT * FROM dbo.CSVToTable(@customer_ids)))
    GROUP BY p.manual_id, p.name
    ORDER BY total DESC;
END
