import json

# 读取JSON文件
with open('ipfix-template-elements.json', 'r') as f:
    data = json.load(f)

# 检查每个元素是否都有fullname字段
missing_fullname = []

for element in data[0]['elements']:
    if 'name' in element and 'fullname' not in element:
        missing_fullname.append({
            'id': element['id'],
            'name': element['name']
        })

# 打印缺少fullname字段的元素
print(f"Missing fullname fields: {len(missing_fullname)}")
for item in missing_fullname:
    print(f"ID: {item['id']}, Name: {item['name']}")

# 保存到文件
with open('missing_fullname.txt', 'w') as f:
    for item in missing_fullname:
        f.write(f"ID: {item['id']}, Name: {item['name']}\n")