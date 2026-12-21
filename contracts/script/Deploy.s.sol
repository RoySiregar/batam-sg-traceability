// SPDX-License-Identifier: MIT
pragma solidity ^0.8.24;

import {Script, console2} from "forge-std/Script.sol";
import {BatchRegistry} from "../src/BatchRegistry.sol";

contract Deploy is Script {
    function run() external returns (BatchRegistry registry) {
        uint256 deployerPrivateKey = vm.envUint("PRIVATE_KEY");
        address supplier = vm.envAddress("SUPPLIER_ADDRESS");
        address qc = vm.envAddress("QC_ADDRESS");
        address buyer = vm.envAddress("BUYER_ADDRESS");

        require(supplier != address(0), "SUPPLIER_ADDRESS required");
        require(qc != address(0), "QC_ADDRESS required");
        require(buyer != address(0), "BUYER_ADDRESS required");

        vm.startBroadcast(deployerPrivateKey);

        registry = new BatchRegistry();
        registry.grantRole(registry.SUPPLIER_ROLE(), supplier);
        registry.grantRole(registry.QC_ROLE(), qc);
        registry.grantRole(registry.BUYER_ROLE(), buyer);

        vm.stopBroadcast();

        console2.log("BatchRegistry deployed at:");
        console2.logAddress(address(registry));
        console2.log("Supplier role granted to:");
        console2.logAddress(supplier);
        console2.log("QC role granted to:");
        console2.logAddress(qc);
        console2.log("Buyer role granted to:");
        console2.logAddress(buyer);
    }
}
