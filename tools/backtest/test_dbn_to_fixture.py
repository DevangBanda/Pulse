from dbn_to_fixture import diff_book, _aggressor

def test_aggressor_polarity():
    assert _aggressor("B") == "Buy"
    assert _aggressor("A") == "Sell"
    assert _aggressor("N") == "Unknown"
    assert _aggressor("X") == "Unknown"

def test_diff_emits_add_update_delete():
    prev = {"Bid": {21050.00: 10}, "Ask": {21050.25: 5}}
    curr = {"Bid": {21050.00: 12, 21049.75: 8}, "Ask": {}}
    evs = diff_book(prev, curr)
    kinds = {(e["side"], e["action"], e["price"]) for e in evs}
    assert ("Bid", "Update", 21050.00) in kinds   # size changed 10 -> 12
    assert ("Bid", "Add", 21049.75) in kinds       # new level
    assert ("Ask", "Delete", 21050.25) in kinds    # removed
    assert all(e["kind"] == "level2" for e in evs)

def test_diff_no_change_is_empty():
    book = {"Bid": {21050.00: 10}, "Ask": {21050.25: 5}}
    assert diff_book(dict(Bid=dict(book["Bid"]), Ask=dict(book["Ask"])), book) == []
