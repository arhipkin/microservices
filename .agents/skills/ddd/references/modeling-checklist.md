# Modeling checklist

- What business rule must always hold?
- Who owns the rule and data?
- What is the aggregate consistency boundary?
- Which operations need one local transaction?
- Which transitions can be eventually consistent?
- What language does this context use?
- Which events are internal domain facts versus public integration contracts?
- What happens on duplicate, delayed, out-of-order or permanently failed messages?
