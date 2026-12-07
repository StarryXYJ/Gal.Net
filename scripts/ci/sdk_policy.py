"""Validate an SDK version against the repository's global.json policy."""
import re


def matches_sdk_policy(actual, sdk):
    expected = sdk["version"]
    roll_forward = sdk.get("rollForward", "patch")
    if roll_forward == "disable":
        return actual == expected
    if roll_forward != "latestPatch":
        raise ValueError(f"Unsupported SDK rollForward policy: {roll_forward}")

    version_pattern = r"(\d+)\.(\d+)\.(\d+)"
    actual_match = re.fullmatch(version_pattern, actual)
    expected_match = re.fullmatch(version_pattern, expected)
    if not actual_match or not expected_match:
        return False
    actual_parts = tuple(map(int, actual_match.groups()))
    expected_parts = tuple(map(int, expected_match.groups()))
    same_feature_band = (actual_parts[0] == expected_parts[0]
                         and actual_parts[1] == expected_parts[1]
                         and actual_parts[2] // 100 == expected_parts[2] // 100)
    return same_feature_band and actual_parts >= expected_parts
