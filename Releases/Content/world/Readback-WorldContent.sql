-- Read-only exact public76-template inspection in the SELECTED world database.
SET NAMES utf8mb4 COLLATE utf8mb4_bin;
SELECT JSON_OBJECT('Wcid',w.class_Id,'ClassName',w.class_Name,'WeenieType',w.type,
'Int',COALESCE((SELECT JSON_OBJECTAGG(CAST(p.type AS CHAR),p.value) FROM weenie_properties_int p WHERE p.object_Id=w.class_Id),JSON_OBJECT()),
'Float',COALESCE((SELECT JSON_OBJECTAGG(CAST(p.type AS CHAR),p.value) FROM weenie_properties_float p WHERE p.object_Id=w.class_Id),JSON_OBJECT()),
'Bool',COALESCE((SELECT JSON_OBJECTAGG(CAST(p.type AS CHAR),CAST(p.value AS UNSIGNED)) FROM weenie_properties_bool p WHERE p.object_Id=w.class_Id),JSON_OBJECT()),
'DID',COALESCE((SELECT JSON_OBJECTAGG(CAST(p.type AS CHAR),p.value) FROM weenie_properties_d_i_d p WHERE p.object_Id=w.class_Id),JSON_OBJECT()),
'String',COALESCE((SELECT JSON_OBJECTAGG(CAST(p.type AS CHAR),p.value) FROM weenie_properties_string p WHERE p.object_Id=w.class_Id),JSON_OBJECT())) AS Definition
FROM weenie w WHERE w.class_Id BETWEEN 900001 AND 900022 OR w.class_Id BETWEEN 900100 AND 900153 ORDER BY w.class_Id;
